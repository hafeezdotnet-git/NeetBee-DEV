// Text-to-speech inside the NEET BEE Android app.
//
// Android's in-app browser (WebView) has no window.speechSynthesis, so the audio learning page said
// "Speech is not supported in this browser". The app gives the page the phone's own text-to-speech as
// window.NeetBeeNativeTts (Mobile/MobileApp/Platforms/Android/NativeSpeechBridge.cs). This file wraps it
// in the standard speechSynthesis / SpeechSynthesisUtterance API, so voice-qa.js works unchanged.
// In ordinary browsers (and in the app on a device whose WebView does support speech) it does nothing.
// Must load before voice-qa.js, which reads window.speechSynthesis when it starts.
(function () {
    "use strict";

    var bridge = window.NeetBeeNativeTts;
    if (!bridge || "speechSynthesis" in window) return;

    function on(target, type, fn) { (target._listeners[type] = target._listeners[type] || []).push(fn); }
    function off(target, type, fn) {
        var list = target._listeners[type];
        if (list) target._listeners[type] = list.filter(function (f) { return f !== fn; });
    }
    function emit(target, type, extra) {
        var ev = { type: type, target: target, utterance: target, charIndex: 0, elapsedTime: 0 };
        if (extra) for (var key in extra) ev[key] = extra[key];
        var handler = target["on" + type];
        try { if (typeof handler === "function") handler.call(target, ev); } catch (e) { console.error(e); }
        (target._listeners[type] || []).slice().forEach(function (fn) {
            try { fn.call(target, ev); } catch (e) { console.error(e); }
        });
    }

    function Utterance(text) {
        this.text = text == null ? "" : String(text);
        this.lang = "";
        this.voice = null;
        this.rate = 1;
        this.pitch = 1;
        this.volume = 1;
        this.onstart = this.onend = this.onerror = this.onpause = this.onresume = this.onboundary = this.onmark = null;
        this._listeners = {};
    }
    Utterance.prototype.addEventListener = function (type, fn) { on(this, type, fn); };
    Utterance.prototype.removeEventListener = function (type, fn) { off(this, type, fn); };

    var queue = [];
    var current = null;     // the utterance being spoken (or paused)
    var currentId = null;   // id of the native request for it; null while paused
    var seq = 0;
    var paused = false;
    var voices = [];

    function loadVoices() {
        var list = [];
        try { list = JSON.parse(bridge.getVoices() || "[]"); } catch (e) { list = []; }
        voices = list.map(function (v) {
            return { name: v.name, lang: v.lang, voiceURI: v.name, localService: true, "default": !!v["default"] };
        });
        return voices.length > 0;
    }

    function update() {
        synth.speaking = !!current;
        synth.pending = queue.length > 0;
        synth.paused = paused;
    }

    function start(u) {
        var id = "nb" + (++seq);
        currentId = id;
        var text = (u.text || "").trim();
        if (!text) {
            // Nothing to say (used to "unlock" speech on the first tap): finish straight away.
            setTimeout(function () { finish(id, "end"); }, 0);
            return;
        }
        var lang = u.lang || (u.voice && u.voice.lang) || "";
        var rate = Number(u.rate), pitch = Number(u.pitch), volume = u.volume == null ? 1 : Number(u.volume);
        bridge.speak(id, text, lang, u.voice ? u.voice.name : "",
            isFinite(rate) ? rate : 1, isFinite(pitch) ? pitch : 1, isFinite(volume) ? volume : 1);
    }

    function next() {
        if (paused || current) return;
        current = queue.shift() || null;
        update();
        if (current) start(current);
    }

    function finish(id, type, detail) {
        if (id !== currentId || !current) return;
        var u = current;
        current = null;
        currentId = null;
        update();
        if (type === "end") emit(u, "end");
        else emit(u, "error", { error: "synthesis-failed", detail: detail || "" });
        next();
    }

    var synth = {
        speaking: false,
        pending: false,
        paused: false,
        onvoiceschanged: null,
        _listeners: {},
        getVoices: function () {
            if (!voices.length) loadVoices();
            return voices.slice();
        },
        speak: function (u) {
            if (!(u instanceof Utterance)) return;
            queue.push(u);
            update();
            next();
        },
        cancel: function () {
            var waiting = queue, spoken = current;
            queue = [];
            current = null;
            currentId = null;
            paused = false;
            update();
            try { bridge.stop(); } catch (e) { /* ignore */ }
            if (spoken) emit(spoken, "error", { error: "interrupted" });
            waiting.forEach(function (u) { emit(u, "error", { error: "canceled" }); });
        },
        // The phone's engine cannot pause mid-sentence: pause stops the current sentence, and
        // resume says that sentence again from its start.
        pause: function () {
            if (paused) return;
            paused = true;
            if (current) {
                currentId = null;
                try { bridge.stop(); } catch (e) { /* ignore */ }
                emit(current, "pause");
            }
            update();
        },
        resume: function () {
            if (!paused) return;
            paused = false;
            update();
            if (current) {
                emit(current, "resume");
                start(current);
            } else {
                next();
            }
        },
        addEventListener: function (type, fn) { on(synth, type, fn); },
        removeEventListener: function (type, fn) { off(synth, type, fn); }
    };

    // Called by the app (NativeSpeechBridge.Raise).
    window.__neetbeeNativeSpeech = {
        onNative: function (id, type, detail) {
            if (type === "ready") {
                if (loadVoices()) emit(synth, "voiceschanged");
                return;
            }
            if (type === "unavailable") return;
            if (id !== currentId || !current) return;
            if (type === "start") emit(current, "start");
            else if (type === "end" || type === "error") finish(id, type, detail);
        }
    };

    window.SpeechSynthesisUtterance = Utterance;
    window.speechSynthesis = synth;

    // Stop talking when leaving the page.
    window.addEventListener("pagehide", function () {
        queue = [];
        current = null;
        currentId = null;
        try { bridge.stop(); } catch (e) { /* ignore */ }
    });
})();
