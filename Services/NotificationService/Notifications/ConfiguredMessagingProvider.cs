using iTutor.Common.Notifications;
using iTutor.NotificationService.Configuration;

namespace iTutor.NotificationService.Notifications;

/// <summary>Chooses the SMS / WhatsApp provider for each message from the saved settings (Twilio or Stub).</summary>
public sealed class ConfiguredMessagingProvider(
    MessagingSettingsStore settings,
    TwilioMessagingProvider twilio,
    StubMessagingProvider stub) : IMessagingProvider
{
    public async Task<bool> SendAsync(string phoneNumber, NotificationChannel channel, string text, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        if (!current.IsEnabled)
            return false; // Switched off on Admin > WhatsApp Provider.

        var provider = string.Equals(current.Provider, MessagingOptions.TwilioProvider, StringComparison.OrdinalIgnoreCase)
            ? (IMessagingProvider)twilio
            : stub;
        return await provider.SendAsync(phoneNumber, channel, text, cancellationToken);
    }
}
