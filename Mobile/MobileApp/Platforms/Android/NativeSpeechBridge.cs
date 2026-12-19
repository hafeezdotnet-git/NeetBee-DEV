using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Android.Speech.Tts;
using Android.Webkit;
using Java.Interop;
using AWebView = Android.Webkit.WebView;
// MAUI also has Microsoft.Maui.Media.TextToSpeech, so name Android's one explicitly.
using AndroidTts = Android.Speech.Tts.TextToSpeech;

namespace iTutor.Mobile;

/// <summary>
/// Android's WebView has no Web Speech API (window.speechSynthesis), so the website's audio learning
/// page could not read questions aloud in the app. This object gives the page the phone's own
/// text-to-speech engine as <c>window.NeetBeeNativeTts</c>; the website's /js/native-speech.js wraps it
/// in the standard speechSynthesis API, so the page's code is the same in the app and in browsers.
///
/// Events go back to the page as calls to <c>window.__neetbeeNativeSpeech.onNative(id, type, detail)</c>,
/// with type "ready", "unavailable", "start", "end" or "error".
/// </summary>
public sealed class NativeSpeechBridge : Java.Lang.Object, AndroidTts.IOnInitListener
{
	public const string JavaScriptName = "NeetBeeNativeTts";

	static readonly ConditionalWeakTable<AWebView, NativeSpeechBridge> Attached = new();

	readonly WeakReference<AWebView> _webView;
	readonly AndroidTts _tts;
	volatile bool _ready;
	volatile bool _failed;

	NativeSpeechBridge(AWebView webView)
	{
		_webView = new WeakReference<AWebView>(webView);
		_tts = new AndroidTts(webView.Context, this);
		_tts.SetOnUtteranceProgressListener(new ProgressListener(this));
	}

	/// <summary>Adds the bridge to a WebView once. Must run before the first page loads.</summary>
	public static void AttachTo(AWebView webView)
	{
		if (Attached.TryGetValue(webView, out _))
			return;
		var bridge = new NativeSpeechBridge(webView);
		Attached.Add(webView, bridge);
		webView.AddJavascriptInterface(bridge, JavaScriptName);
	}

	/// <summary>Stops speech, for example when the app goes to the background.</summary>
	public static void StopAll(AWebView webView)
	{
		if (Attached.TryGetValue(webView, out var bridge))
			bridge.Stop();
	}

	public void OnInit(OperationResult status)
	{
		_ready = status == OperationResult.Success;
		_failed = !_ready;
		Raise(string.Empty, _ready ? "ready" : "unavailable", string.Empty);
	}

	// ---------- Called from JavaScript (on the WebView's JavaBridge thread) ----------

	[JavascriptInterface, Export("isReady")]
	public bool IsReady() => _ready;

	[JavascriptInterface, Export("isAvailable")]
	public bool IsAvailable() => !_failed;

	/// <summary>Installed voices that work offline, as JSON: [{ "name", "lang", "default" }].</summary>
	[JavascriptInterface, Export("getVoices")]
	public string GetVoices()
	{
		if (!_ready)
			return "[]";
		try
		{
			var defaultName = _tts.DefaultVoice?.Name;
			var array = new JsonArray();
			foreach (var voice in (_tts.Voices ?? []).OrderBy(v => v.Name, StringComparer.Ordinal))
			{
				if (voice.IsNetworkConnectionRequired)
					continue;
				if (voice.Features?.Contains(AndroidTts.Engine.KeyFeatureNotInstalled) == true)
					continue;
				array.Add(new JsonObject
				{
					["name"] = voice.Name,
					["lang"] = voice.Locale?.ToLanguageTag() ?? string.Empty,
					["default"] = voice.Name == defaultName,
				});
			}
			return array.ToJsonString();
		}
		catch
		{
			return "[]";
		}
	}

	[JavascriptInterface, Export("speak")]
	public void Speak(string? id, string? text, string? lang, string? voiceName, double rate, double pitch, double volume)
	{
		id ??= string.Empty;
		if (!_ready)
		{
			Raise(id, "error", "not-ready");
			return;
		}

		try
		{
			var voice = string.IsNullOrEmpty(voiceName) ? null : _tts.Voices?.FirstOrDefault(v => v.Name == voiceName);
			if (voice is not null)
				_tts.SetVoice(voice);
			else if (!string.IsNullOrEmpty(lang))
				_tts.SetLanguage(Java.Util.Locale.ForLanguageTag(lang));

			_tts.SetSpeechRate((float)Math.Clamp(double.IsFinite(rate) ? rate : 1, 0.1, 4));
			_tts.SetPitch((float)Math.Clamp(double.IsFinite(pitch) ? pitch : 1, 0.1, 4));

			var parameters = new Android.OS.Bundle();
			parameters.PutFloat(AndroidTts.Engine.KeyParamVolume, (float)Math.Clamp(double.IsFinite(volume) ? volume : 1, 0, 1));

			var result = _tts.Speak(text ?? string.Empty, QueueMode.Flush, parameters, id);
			if (result != OperationResult.Success)
				Raise(id, "error", "synthesis-failed");
		}
		catch
		{
			Raise(id, "error", "synthesis-failed");
		}
	}

	[JavascriptInterface, Export("stop")]
	public void Stop()
	{
		if (_ready)
			_tts.Stop();
	}

	// ---------- Back to JavaScript ----------

	void Raise(string? id, string type, string detail)
	{
		if (!_webView.TryGetTarget(out var webView))
			return;
		var script = "window.__neetbeeNativeSpeech&&window.__neetbeeNativeSpeech.onNative("
			+ Js(id) + "," + Js(type) + "," + Js(detail) + ")";
		webView.Post(() =>
		{
			try { webView.EvaluateJavascript(script, null); }
			catch { /* the WebView has gone */ }
		});
	}

	static string Js(string? value) => "\"" + JsonEncodedText.Encode(value ?? string.Empty, JavaScriptEncoder.Default) + "\"";

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			try { _tts.Stop(); _tts.Shutdown(); } catch { /* already shut down */ }
		}
		base.Dispose(disposing);
	}

	sealed class ProgressListener(NativeSpeechBridge bridge) : UtteranceProgressListener
	{
		public override void OnStart(string? utteranceId) => bridge.Raise(utteranceId, "start", string.Empty);

		public override void OnDone(string? utteranceId) => bridge.Raise(utteranceId, "end", string.Empty);

#pragma warning disable CS0672, CS0618 // required override of the old (API < 21) error callback
		public override void OnError(string? utteranceId) => bridge.Raise(utteranceId, "error", "synthesis-failed");
#pragma warning restore CS0672, CS0618

		public override void OnError(string? utteranceId, TextToSpeechError errorCode) =>
			bridge.Raise(utteranceId, "error", errorCode.ToString());

		// Stop() was called by the page (cancel / pause); the page already knows.
		public override void OnStop(string? utteranceId, bool interrupted) { }
	}
}
