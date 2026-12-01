using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace iTutor.Web.Services;

public sealed record WhatsAppSendResult(bool Success, string? MessageId, string? Error);

/// <summary>
/// Sends WhatsApp messages through the WhatsApp Cloud API. Business-initiated messages must use approved templates:
/// text-only messages use WhatsApp:TemplateName (body variable {{1}} = the text); messages with an image use
/// WhatsApp:ImageTemplateName (image header + body variable {{1}}). Images are uploaded once per send and reused.
/// Settings: WhatsApp:PhoneNumberId and WhatsApp:AccessToken (environment variables), WhatsApp:TemplateName,
/// WhatsApp:ImageTemplateName, WhatsApp:TemplateLanguage, WhatsApp:GraphVersion and WhatsApp:DefaultCountryCode.
/// </summary>
public sealed class WhatsAppClient(HttpClient http, IConfiguration configuration, ILogger<WhatsAppClient> logger)
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(configuration["WhatsApp:PhoneNumberId"])
        && !string.IsNullOrWhiteSpace(configuration["WhatsApp:AccessToken"])
        && !string.IsNullOrWhiteSpace(configuration["WhatsApp:TemplateName"]);

    public bool CanSendImages =>
        IsConfigured && !string.IsNullOrWhiteSpace(configuration["WhatsApp:ImageTemplateName"]);

    /// <summary>Digits only with the country code. A 10-digit number (or 0 + 10 digits) gets the default country code. Null when unusable.</summary>
    public string? NormalizePhone(string raw)
    {
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.Length == 11 && digits[0] == '0') digits = digits[1..];
        if (digits.Length == 10) digits = (configuration["WhatsApp:DefaultCountryCode"] ?? "91") + digits;
        return digits.Length is >= 8 and <= 15 ? digits : null;
    }

    /// <summary>Uploads an image to WhatsApp and returns its media id, for use in image messages.</summary>
    public async Task<(string? MediaId, string? Error)> UploadImageAsync(byte[] bytes, string fileName, string contentType, CancellationToken ct)
    {
        using var content = new MultipartFormDataContent
        {
            { new StringContent("whatsapp"), "messaging_product" }
        };
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Add(file, "file", fileName);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Version}/{PhoneNumberId}/media") { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", configuration["WhatsApp:AccessToken"]);

        try
        {
            using var response = await http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("WhatsApp image upload failed with HTTP {Status}", (int)response.StatusCode);
                return (null, $"Image upload failed (HTTP {(int)response.StatusCode}).");
            }

            using var document = JsonDocument.Parse(text);
            return (document.RootElement.GetProperty("id").GetString(), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "WhatsApp image upload failed");
            return (null, "Image upload failed. Try again.");
        }
    }

    /// <summary>
    /// Sends one message. With a media id it uses the image template (image header, text in the body); without one it uses the text template.
    /// </summary>
    public async Task<WhatsAppSendResult> SendAsync(string toDigits, string text, string? mediaId, CancellationToken ct)
    {
        var template = mediaId is null
            ? configuration["WhatsApp:TemplateName"]
            : configuration["WhatsApp:ImageTemplateName"];
        var language = configuration["WhatsApp:TemplateLanguage"] ?? "en_US";

        var components = new List<object>();
        if (mediaId is not null)
        {
            components.Add(new { type = "header", parameters = new object[] { new { type = "image", image = new { id = mediaId } } } });
        }
        components.Add(new { type = "body", parameters = new object[] { new { type = "text", text } } });

        var payload = new
        {
            messaging_product = "whatsapp",
            to = toDigits,
            type = "template",
            template = new { name = template, language = new { code = language }, components }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Version}/{PhoneNumberId}/messages")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", configuration["WhatsApp:AccessToken"]);

        try
        {
            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("WhatsApp send failed with HTTP {Status}", (int)response.StatusCode);
                return new WhatsAppSendResult(false, null, $"HTTP {(int)response.StatusCode}");
            }

            using var document = JsonDocument.Parse(body);
            var id = document.RootElement.GetProperty("messages")[0].GetProperty("id").GetString();
            return new WhatsAppSendResult(true, id, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "WhatsApp send failed");
            return new WhatsAppSendResult(false, null, ex.GetType().Name);
        }
    }

    private string Version => configuration["WhatsApp:GraphVersion"] ?? "v21.0";
    private string? PhoneNumberId => configuration["WhatsApp:PhoneNumberId"];
}
