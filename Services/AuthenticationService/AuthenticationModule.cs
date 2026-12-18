using iTutor.AuthenticationService.CaptchaService;
using iTutor.AuthenticationService.Configuration;
using iTutor.AuthenticationService.Data;
using iTutor.AuthenticationService.Entities;
using iTutor.AuthenticationService.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace iTutor.AuthenticationService;

/// <summary>
/// Registers the sign-in logic and its data access. The host also registers INotificationClient and INotificationQueue,
/// because that choice (HTTP or in process) depends on the architecture.
/// </summary>
public static class AuthenticationModule
{
    public static IServiceCollection AddAuthenticationModule(this IServiceCollection services, IConfiguration configuration)
    {
        // ---- Configuration (validated at startup) ----
        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AuthOptions>, AuthOptionsValidator>();
        services.Configure<AdminApiOptions>(configuration.GetSection(AdminApiOptions.SectionName));

        // ---- Data access ----
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("NeetBee")));

        // ---- Business logic ----
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<ITokenService, TokenService>();
        services.AddSingleton<IAccessTokenReader, AccessTokenReader>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<AdminUserManagementService>();
        services.AddSingleton<CaptchaGenerator>();
        services.AddSingleton<CaptchaValidator>();

        // Outbound HTTP client. Used to ask Google's userinfo endpoint who a Gmail sign-in token belongs to.
        services.AddHttpClient(AuthService.GoogleUserInfoClient, client =>
        {
            client.BaseAddress = new Uri("https://openidconnect.googleapis.com/");
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        return services;
    }
}
