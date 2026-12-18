using iTutor.Web.Services;

namespace iTutor.Web.Architecture;

/// <summary>The existing wiring: account, tutorial and email calls leave this process over HTTP.</summary>
public static class RemoteServices
{
    public static IServiceCollection AddRemoteServices(this IServiceCollection services, IConfiguration configuration)
    {
        var gatewayUrl = configuration["Gateway:BaseUrl"]
            ?? throw new InvalidOperationException("Gateway:BaseUrl is not configured.");

        // Voice Q&A and audio speech: TutorialService, reached through the gateway with the user's access token.
        services.AddHttpClient<ITutorialClient, TutorialClient>(client =>
        {
            client.BaseAddress = new Uri(gatewayUrl.TrimEnd('/') + "/");
            client.Timeout = Timeout.InfiniteTimeSpan;   // UpstreamTimeoutHandler sets the limit
        })
        .AddHttpMessageHandler(() => new UpstreamTimeoutHandler(TimeSpan.FromSeconds(20)))
        .AddHttpMessageHandler<CorrelationIdHandler>();

        // Server-to-server calls to the gateway. The browser never talks to the gateway directly.
        // CorrelationIdHandler passes this request's correlation ID on, so the gateway and service logs match it.
        services.AddHttpClient<IIdentityClient, GatewayClient>(client =>
        {
            client.BaseAddress = new Uri(gatewayUrl.TrimEnd('/') + "/");
            client.Timeout = Timeout.InfiniteTimeSpan;   // UpstreamTimeoutHandler sets the limit
        })
        // Longer than the slowest step behind it (a one-time code email, at most 20 s).
        .AddHttpMessageHandler(() => new UpstreamTimeoutHandler(TimeSpan.FromSeconds(30)))
        .AddHttpMessageHandler<CorrelationIdHandler>();

        // Email to Users: calls the notification service (SMTP) with the shared key.
        var notificationUrl = configuration["NotificationService:BaseUrl"] ?? "http://localhost:5002/";
        services.AddHttpClient<IEmailDeliveryClient, EmailDeliveryClient>(client =>
        {
            client.BaseAddress = new Uri(notificationUrl.TrimEnd('/') + "/");
            client.Timeout = Timeout.InfiniteTimeSpan;
        })
        .AddHttpMessageHandler(() => new UpstreamTimeoutHandler(TimeSpan.FromMinutes(10)));

        return services;
    }
}
