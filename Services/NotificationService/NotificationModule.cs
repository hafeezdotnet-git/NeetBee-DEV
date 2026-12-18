using iTutor.NotificationService.Configuration;
using iTutor.NotificationService.Email;
using iTutor.NotificationService.Notifications;

namespace iTutor.NotificationService;

/// <summary>Registers email, SMS and WhatsApp delivery with their settings and templates.</summary>
public static class NotificationModule
{
    public static IServiceCollection AddNotificationModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<NotificationApiOptions>(configuration.GetSection(NotificationApiOptions.SectionName));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<MessagingOptions>(configuration.GetSection(MessagingOptions.SectionName));

        // ---- Email (SMTP, "Email" section) ----
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<EmailSettingsStore>();
        services.AddSingleton<ICustomEmailService, CustomEmailService>();

        // ---- SMS / WhatsApp provider: settings come from Admin > WhatsApp Provider (Messaging section is the fallback) ----
        services.AddSingleton<MessagingSettingsStore>();
        services.AddSingleton<StubMessagingProvider>();
        services.AddHttpClient<TwilioMessagingProvider>(client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddScoped<IMessagingProvider, ConfiguredMessagingProvider>();

        services.AddSingleton<EmailTemplateStore>();
        services.AddScoped<INotificationService, NotificationDispatcher>();
        return services;
    }
}
