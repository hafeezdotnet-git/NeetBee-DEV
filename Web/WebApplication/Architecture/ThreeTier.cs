using System.Reflection;
using System.Security.Claims;
using System.Threading.RateLimiting;
using iTutor.AuthenticationService;
using iTutor.AuthenticationService.Configuration;
using iTutor.AuthenticationService.Controllers;
using iTutor.AuthenticationService.Services;
using iTutor.Common.Notifications;
using iTutor.NotificationService;
using iTutor.NotificationService.Controllers;
using iTutor.PaymentService;
using iTutor.PaymentService.Controllers;
using iTutor.TutorialService;
using iTutor.TutorialService.Controllers;
using iTutor.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace iTutor.Web.Architecture;

/// <summary>
/// Three-tier mode: this one process holds the presentation layer (pages and /api), the business layer and the data
/// access layer. The gateway and the separate services are not used.
/// </summary>
public static class ThreeTier
{
    private const string CorsPolicy = "Frontend";

    /// <summary>Same limit as the API gateway.</summary>
    private const int RequestsPerMinute = 50;

    private static readonly Assembly[] ApiAssemblies =
        [typeof(AuthController).Assembly, typeof(PaymentsController).Assembly, typeof(TutorialController).Assembly];

    /// <summary>
    /// MVC finds the controllers of every referenced project by itself. They are removed here so that they are published
    /// only in three-tier mode, and the internal notification API never is.
    /// </summary>
    public static IMvcBuilder UseServiceControllers(this IMvcBuilder mvc, bool threeTier)
    {
        Assembly[] all = [.. ApiAssemblies, typeof(NotificationsController).Assembly];
        mvc.ConfigureApplicationPartManager(manager =>
        {
            foreach (var part in manager.ApplicationParts
                .OfType<Microsoft.AspNetCore.Mvc.ApplicationParts.AssemblyPart>().Where(p => all.Contains(p.Assembly)).ToList())
                manager.ApplicationParts.Remove(part);
        });
        if (!threeTier) return mvc;

        foreach (var assembly in ApiAssemblies) mvc.AddApplicationPart(assembly);
        return mvc.AddMvcOptions(options => options.Conventions.Add(new ServiceApiConvention(ApiAssemblies)));
    }

    /// <summary>Registers the business and data access layers, and the in-process clients the pages use.</summary>
    public static IServiceCollection AddThreeTierServices(this IServiceCollection services, IConfiguration configuration)
    {
        CheckSettings(configuration);

        services.AddAuthenticationModule(configuration);
        services.AddPaymentModule(configuration);
        services.AddNotificationModule(configuration);
        services.AddTutorialModule();

        services.AddScoped<INotificationClient, InProcessNotificationClient>();
        services.AddNeetBeeNotificationQueue();
        services.AddScoped<IIdentityClient, InProcessIdentityClient>();
        services.AddScoped<ITutorialClient, InProcessTutorialClient>();
        services.AddScoped<IEmailDeliveryClient, InProcessEmailDeliveryClient>();

        services.AddProblemDetails();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = RequestsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
        });

        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        services.AddCors(options => options.AddPolicy(CorsPolicy, policy => policy
            .WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("X-Correlation-Id")));
        return services;
    }

    /// <summary>Access tokens (Bearer) for the API endpoints. The website pages keep using their cookies.</summary>
    public static AuthenticationBuilder AddServiceApiTokens(this AuthenticationBuilder builder, IConfiguration configuration) =>
        builder.AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = AccessTokenRules.For(ReadJwt(configuration));
        });

    /// <summary>Error responses, CORS and rate limit for the API endpoints. Call after UseRouting.</summary>
    public static IApplicationBuilder UseServiceApi(this global::Microsoft.AspNetCore.Builder.WebApplication app) =>
        app.UseWhen(IsServiceApi, api =>
        {
            api.UseExceptionHandler(errorApp => errorApp.Run(async context =>
            {
                var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
                context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ThreeTier).FullName!)
                    .LogError(error, "Unhandled error for {Method} {Path}", context.Request.Method, context.Request.Path);

                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Title = "Server error",
                    Status = StatusCodes.Status500InternalServerError,
                    Detail = app.Environment.IsDevelopment() ? error?.Message : "An unexpected error occurred."
                });
            }));
            api.Use((context, next) =>
            {
                // API callers get the plain status code, not the website's System Error page.
                if (context.Features.Get<IStatusCodePagesFeature>() is { } statusPages) statusPages.Enabled = false;
                return next(context);
            });
            api.UseCors(CorsPolicy);
            api.UseRateLimiter();
        });

    /// <summary>Keeps the website's cookie identity away from the API endpoints. Call between authentication and authorization.</summary>
    public static IApplicationBuilder UseServiceApiIdentity(this global::Microsoft.AspNetCore.Builder.WebApplication app) =>
        app.UseWhen(IsServiceApi, api => api.Use((context, next) =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity());
            return next(context);
        }));

    private static bool IsServiceApi(HttpContext context) =>
        context.Request.Path.StartsWithSegments("/api/auth")
        || context.Request.Path.StartsWithSegments("/api/payments")
        || context.Request.Path.StartsWithSegments("/api/tutorial");

    private static JwtOptions ReadJwt(IConfiguration configuration) =>
        configuration.GetSection($"{AuthOptions.SectionName}:Jwt").Get<JwtOptions>() ?? new JwtOptions();

    /// <summary>Stops startup with a clear message when a setting this mode needs is missing.</summary>
    private static void CheckSettings(IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("NeetBee")))
            throw new InvalidOperationException("Three-tier mode needs ConnectionStrings:NeetBee.");
        if (ReadJwt(configuration).SigningKey.Length < 32)
            throw new InvalidOperationException(
                "Three-tier mode needs Authentication:Jwt:SigningKey (at least 32 characters). Set it with the environment variable Authentication__Jwt__SigningKey.");
        var authType = configuration["Authentication:Auth_type"];
        if (authType is not null && !string.Equals(authType, AuthOptions.TokenBasedMode, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Three-tier mode needs Authentication:Auth_type to be 'TokenBased'.");
    }
}
