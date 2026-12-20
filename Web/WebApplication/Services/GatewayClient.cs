using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace iTutor.Web.Services;

public sealed record TokenResponse(string AccessToken, string RefreshToken, string TokenType, int ExpiresIn, bool MustChangePassword = false, bool ProfileRequired = false);

/// <summary>A user found by the admin search.</summary>
public sealed record AdminUserMatch(int Id, string UserName, string Email, string? MobileNumber, bool IsActive, bool MustChangePassword);

/// <summary>A user as the admin User Management page shows them.</summary>
public sealed record ManagedUser(int Id, string UserName, string Email, string? MobileNumber, bool IsActive, bool MustChangePassword, DateTime CreatedAt);

public sealed record CurrentUser(string Id, string UserName);
public sealed record CaptchaChallenge(string Id, string ImageData);

public sealed record GatewayResult<T>(bool Ok, T? Value, string? Error);

/// <summary>Whether a user name or email address is already registered.</summary>
public sealed record AvailabilityResult(bool UserNameTaken, bool EmailTaken);

/// <summary>The details a member saves on the complete-profile page.</summary>
public sealed record ProfileInput(string MobileNumber, string FirstName, string LastName, string Gender, string Address, string City, string State, string Pin);

/// <summary>The signed-in member's own saved details, shown on Settings > Profile.</summary>
public sealed record MemberProfile(string UserName, string Email, string? MobileNumber, string? FirstName, string? LastName,
    string? Gender, string? Address, string? City, string? State, string? Pin);

/// <summary>Calls the API Gateway (and through it, the authentication service) from the server.</summary>
public sealed class GatewayClient(HttpClient http, IConfiguration configuration) : IIdentityClient
{
    private const string Unreachable = "Cannot reach the sign-in service. Please try again shortly.";
    private const string Unexpected = "Unexpected response from the sign-in service.";
    private const string NotConfigured = "Admin access is not configured. Set AdminApi:Key on the web app and the auth service.";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private string AdminKey => configuration["AdminApi:Key"] ?? string.Empty;

    public async Task<GatewayResult<CaptchaChallenge>> GetCaptchaAsync(CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync("api/auth/captcha", ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<CaptchaChallenge>(false, default, await ReadErrorAsync(response, ct));
            var captcha = await response.Content.ReadFromJsonAsync<CaptchaChallenge>(JsonOptions, ct);
            return captcha is null ? new(false, default, Unexpected) : new(true, captcha, null);
        }
        catch (HttpRequestException) { return new(false, default, Unreachable); }
    }

    /// <summary>Asks the authentication service whether a user name or email address is already registered.</summary>
    public async Task<GatewayResult<AvailabilityResult>> CheckAvailabilityAsync(string userName, string email, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/availability", new { userName, email }, JsonOptions, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<AvailabilityResult>(false, default, await ReadErrorAsync(response, ct));
            var result = await response.Content.ReadFromJsonAsync<AvailabilityResult>(JsonOptions, ct);
            return result is null ? new(false, default, Unexpected) : new(true, result, null);
        }
        catch (HttpRequestException) { return new(false, default, Unreachable); }
    }

    /// <summary>Saves the signed-in user's details. The authentication service checks every field and the mobile number.</summary>
    public async Task<GatewayResult<bool>> UpdateProfileAsync(string accessToken, ProfileInput input, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, "api/auth/me/profile")
            {
                Content = JsonContent.Create(input, options: JsonOptions)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await http.SendAsync(request, ct);
            return response.IsSuccessStatusCode
                ? new GatewayResult<bool>(true, true, null)
                : new GatewayResult<bool>(false, false, await ReadErrorAsync(response, ct));
        }
        catch (HttpRequestException) { return new(false, false, Unreachable); }
    }

    /// <summary>Reads the signed-in member's own details. The authentication service takes the account from the token.</summary>
    public async Task<GatewayResult<MemberProfile>> GetProfileAsync(string accessToken, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/auth/me/profile");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<MemberProfile>(false, default, await ReadErrorAsync(response, ct));

            var profile = await response.Content.ReadFromJsonAsync<MemberProfile>(JsonOptions, ct);
            return profile is null ? new(false, default, Unexpected) : new(true, profile, null);
        }
        catch (HttpRequestException) { return new(false, default, Unreachable); }
    }

    public async Task<GatewayResult<TokenResponse>> LoginAsync(string username, string password, string captchaId, string captchaAnswer, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/login", new { username, password, captchaId, captchaAnswer }, JsonOptions, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<TokenResponse>(false, default, await ReadErrorAsync(response, ct));

            var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, ct);
            return tokens is null
                ? new GatewayResult<TokenResponse>(false, default, Unexpected)
                : new GatewayResult<TokenResponse>(true, tokens, null);
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<TokenResponse>(false, default, Unreachable);
        }
    }

    public async Task<GatewayResult<TokenResponse>> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/refresh", new { refreshToken }, JsonOptions, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<TokenResponse>(false, default, await ReadErrorAsync(response, ct));

            var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, ct);
            return tokens is null
                ? new GatewayResult<TokenResponse>(false, default, Unexpected)
                : new GatewayResult<TokenResponse>(true, tokens, null);
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<TokenResponse>(false, default, Unreachable);
        }
    }

    /// <summary>Reads the signed-in identity through the gateway, so the claims come from a validated token.</summary>
    public async Task<GatewayResult<CurrentUser>> MeAsync(string accessToken, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/auth/me");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<CurrentUser>(false, default, Unexpected);

            var me = await response.Content.ReadFromJsonAsync<MeResponse>(JsonOptions, ct);
            if (me is null || string.IsNullOrWhiteSpace(me.Id) || string.IsNullOrWhiteSpace(me.UserName))
                return new GatewayResult<CurrentUser>(false, default, Unexpected);

            return new GatewayResult<CurrentUser>(true, new CurrentUser(me.Id, me.UserName), null);
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<CurrentUser>(false, default, Unreachable);
        }
    }

    public async Task<GatewayResult<bool>> RegisterAsync(string userName, string email, string password, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(
                "api/auth/register", new { userName, email, password }, JsonOptions, ct);

            return response.StatusCode == HttpStatusCode.Created
                ? new GatewayResult<bool>(true, true, null)
                : new GatewayResult<bool>(false, false, await ReadErrorAsync(response, ct));
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<bool>(false, false, Unreachable);
        }
    }

    /// <summary>
    /// Signs in with a Gmail account, creating the account on first use. Sends the Google access token;
    /// the auth service asks Google to verify it. Used by both "Login with Gmail" and "Register with Gmail".
    /// </summary>
    public async Task<GatewayResult<TokenResponse>> GoogleSignInAsync(string accessToken, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/google", new { accessToken }, JsonOptions, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<TokenResponse>(false, default, await ReadErrorAsync(response, ct));

            var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, ct);
            return tokens is null
                ? new GatewayResult<TokenResponse>(false, default, Unexpected)
                : new GatewayResult<TokenResponse>(true, tokens, null);
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<TokenResponse>(false, default, Unreachable);
        }
    }

    /// <summary>
    /// Asks the auth service to email a 6-digit sign-in code. Value is the code only in developer testing, otherwise null.
    /// </summary>
    public async Task<GatewayResult<string?>> RequestEmailCodeAsync(string email, string captchaId, string captchaAnswer, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/otp/request", new { email, captchaId, captchaAnswer }, JsonOptions, ct);
            return response.StatusCode == HttpStatusCode.Accepted
                ? new GatewayResult<string?>(true, await ReadDevCodeAsync(response, ct), null)
                : new GatewayResult<string?>(false, null, await ReadErrorAsync(response, ct));
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<string?>(false, null, Unreachable);
        }
    }

    /// <summary>Checks an emailed code. Signs in, or creates the account on first use.</summary>
    public async Task<GatewayResult<TokenResponse>> VerifyEmailCodeAsync(string email, string code, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/otp/verify", new { email, code }, JsonOptions, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<TokenResponse>(false, default, await ReadErrorAsync(response, ct));

            var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, ct);
            return tokens is null
                ? new GatewayResult<TokenResponse>(false, default, Unexpected)
                : new GatewayResult<TokenResponse>(true, tokens, null);
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<TokenResponse>(false, default, Unreachable);
        }
    }

    /// <summary>
    /// Asks the auth service to email a password-reset code. Needs the solved CAPTCHA.
    /// Value is the code only in developer testing, otherwise null.
    /// </summary>
    public async Task<GatewayResult<string?>> RequestPasswordResetAsync(string email, string captchaId, string captchaAnswer, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(
                "api/auth/password/forgot", new { email, captchaId, captchaAnswer }, JsonOptions, ct);

            return response.StatusCode == HttpStatusCode.Accepted
                ? new GatewayResult<string?>(true, await ReadDevCodeAsync(response, ct), null)
                : new GatewayResult<string?>(false, null, await ReadErrorAsync(response, ct));
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<string?>(false, null, Unreachable);
        }
    }

    /// <summary>Checks the emailed reset code and sets the new password.</summary>
    public async Task<GatewayResult<bool>> ResetPasswordAsync(string email, string code, string newPassword, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(
                "api/auth/password/reset", new { email, code, newPassword }, JsonOptions, ct);

            return response.StatusCode == HttpStatusCode.NoContent
                ? new GatewayResult<bool>(true, true, null)
                : new GatewayResult<bool>(false, false, await ReadErrorAsync(response, ct));
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<bool>(false, false, Unreachable);
        }
    }

    /// <summary>
    /// Step 1 of sign-up: the auth service checks the details and emails a code. Nothing is created yet.
    /// Value is the code only in developer testing, otherwise null.
    /// </summary>
    public async Task<GatewayResult<string?>> RequestRegistrationCodeAsync(string userName, string email, string password, string captchaId, string captchaAnswer, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(
                "api/auth/register/request", new { userName, email, password, captchaId, captchaAnswer }, JsonOptions, ct);

            return response.StatusCode == HttpStatusCode.Accepted
                ? new GatewayResult<string?>(true, await ReadDevCodeAsync(response, ct), null)
                : new GatewayResult<string?>(false, null, await ReadErrorAsync(response, ct));
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<string?>(false, null, Unreachable);
        }
    }

    /// <summary>Step 2 of sign-up: checks the emailed code. The account is created and the user is signed in.</summary>
    public async Task<GatewayResult<TokenResponse>> VerifyRegistrationAsync(string email, string code, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/register/verify", new { email, code }, JsonOptions, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<TokenResponse>(false, default, await ReadErrorAsync(response, ct));

            var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, ct);
            return tokens is null
                ? new GatewayResult<TokenResponse>(false, default, Unexpected)
                : new GatewayResult<TokenResponse>(true, tokens, null);
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<TokenResponse>(false, default, Unreachable);
        }
    }

    /// <summary>Best effort: sign-out must succeed locally even if the gateway is unreachable.</summary>
    public async Task LogoutAsync(string refreshToken, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/logout", new { refreshToken }, JsonOptions, ct);
        }
        catch (HttpRequestException)
        {
            // The refresh token will expire on its own; the local cookie is cleared regardless.
        }
    }

    /// <summary>Reads the developer-only code from an accepted response. Null when the response has none.</summary>
    /// <summary>The signed-in user sets a new password. Returns fresh tokens so the session can continue.</summary>
    public async Task<GatewayResult<TokenResponse>> ChangePasswordAsync(string accessToken, string currentPassword, string newPassword, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/password/change")
            {
                Content = JsonContent.Create(new { currentPassword, newPassword }, options: JsonOptions)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<TokenResponse>(false, default, await ReadErrorAsync(response, ct));

            var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, ct);
            return tokens is null
                ? new GatewayResult<TokenResponse>(false, default, Unexpected)
                : new GatewayResult<TokenResponse>(true, tokens, null);
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<TokenResponse>(false, default, Unreachable);
        }
    }

    /// <summary>Admin search by email or mobile number. Server-to-server, protected by the admin key.</summary>
    public async Task<GatewayResult<IReadOnlyList<AdminUserMatch>>> AdminSearchUsersAsync(string query, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(AdminKey))
            return new GatewayResult<IReadOnlyList<AdminUserMatch>>(false, null, NotConfigured);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/admin/users/search")
            {
                Content = JsonContent.Create(new { query }, options: JsonOptions)
            };
            request.Headers.Add("X-Admin-Key", AdminKey);

            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<IReadOnlyList<AdminUserMatch>>(false, null, await ReadErrorAsync(response, ct));

            var users = await response.Content.ReadFromJsonAsync<List<AdminUserMatch>>(JsonOptions, ct);
            return users is null
                ? new GatewayResult<IReadOnlyList<AdminUserMatch>>(false, null, Unexpected)
                : new GatewayResult<IReadOnlyList<AdminUserMatch>>(true, users, null);
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<IReadOnlyList<AdminUserMatch>>(false, null, Unreachable);
        }
    }

    /// <summary>User Management search by "email", "userid" or "mobile".</summary>
    public async Task<GatewayResult<IReadOnlyList<ManagedUser>>> ManageSearchAsync(string by, string query, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(AdminKey))
            return new GatewayResult<IReadOnlyList<ManagedUser>>(false, null, NotConfigured);

        try
        {
            using var response = await SendAdminAsync(HttpMethod.Post, "api/auth/admin/manage/search", new { by, query }, ct);
            if (!response.IsSuccessStatusCode)
                return new GatewayResult<IReadOnlyList<ManagedUser>>(false, null, await ReadErrorAsync(response, ct));

            var users = await response.Content.ReadFromJsonAsync<List<ManagedUser>>(JsonOptions, ct);
            return users is null
                ? new GatewayResult<IReadOnlyList<ManagedUser>>(false, null, Unexpected)
                : new GatewayResult<IReadOnlyList<ManagedUser>>(true, users, null);
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<IReadOnlyList<ManagedUser>>(false, null, Unreachable);
        }
    }

    /// <summary>Locks (active false) or unlocks (active true) an account.</summary>
    public Task<GatewayResult<bool>> ManageSetActiveAsync(int userId, bool active, CancellationToken ct) =>
        ManageCallAsync(HttpMethod.Post, $"api/auth/admin/manage/{userId}/active", new { active }, ct);

    public Task<GatewayResult<bool>> ManageDeleteAsync(int userId, CancellationToken ct) =>
        ManageCallAsync(HttpMethod.Delete, $"api/auth/admin/manage/{userId}", null, ct);

    public Task<GatewayResult<bool>> ManageCreateAsync(string userName, string email, string? mobileNumber, string password, CancellationToken ct) =>
        ManageCallAsync(HttpMethod.Post, "api/auth/admin/manage/create",
            new { userName, email, mobileNumber, password }, ct);

    /// <summary>Checks the admin sign-in CAPTCHA through the auth service. The challenge is used up either way.</summary>
    public async Task<GatewayResult<bool>> VerifyAdminCaptchaAsync(string captchaId, string captchaAnswer, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(AdminKey))
            return new GatewayResult<bool>(false, false, NotConfigured);

        try
        {
            using var response = await SendAdminAsync(HttpMethod.Post, "api/auth/admin/captcha/verify", new { captchaId, captchaAnswer }, ct);
            return response.StatusCode == HttpStatusCode.NoContent
                ? new GatewayResult<bool>(true, true, null)
                : new GatewayResult<bool>(false, false, await ReadErrorAsync(response, ct));
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<bool>(false, false, Unreachable);
        }
    }

    private async Task<GatewayResult<bool>> ManageCallAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(AdminKey))
            return new GatewayResult<bool>(false, false, NotConfigured);

        try
        {
            using var response = await SendAdminAsync(method, path, body, ct);
            return response.IsSuccessStatusCode
                ? new GatewayResult<bool>(true, true, null)
                : new GatewayResult<bool>(false, false, await ReadErrorAsync(response, ct));
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<bool>(false, false, Unreachable);
        }
    }

    private Task<HttpResponseMessage> SendAdminAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        var request = new HttpRequestMessage(method, path)
        {
            Content = body is null ? null : JsonContent.Create(body, options: JsonOptions)
        };
        request.Headers.Add("X-Admin-Key", AdminKey);
        return http.SendAsync(request, ct);
    }

    /// <summary>Admin sets a temporary password for one user. The user must change it at next sign-in.</summary>
    public async Task<GatewayResult<bool>> AdminResetPasswordAsync(int userId, string newPassword, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(AdminKey))
            return new GatewayResult<bool>(false, false, NotConfigured);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"api/auth/admin/users/{userId}/reset-password")
            {
                Content = JsonContent.Create(new { newPassword }, options: JsonOptions)
            };
            request.Headers.Add("X-Admin-Key", AdminKey);

            using var response = await http.SendAsync(request, ct);
            return response.StatusCode == HttpStatusCode.NoContent
                ? new GatewayResult<bool>(true, true, null)
                : new GatewayResult<bool>(false, false, await ReadErrorAsync(response, ct));
        }
        catch (HttpRequestException)
        {
            return new GatewayResult<bool>(false, false, Unreachable);
        }
    }

    private static async Task<string?> ReadDevCodeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<DevCodeResponse>(JsonOptions, ct);
            return body?.DevCode;
        }
        catch (JsonException)
        {
            return null; // empty body, as in production
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>(JsonOptions, ct);
            if (!string.IsNullOrWhiteSpace(problem?.Detail))
                return problem!.Detail!;
        }
        catch (JsonException)
        {
            // Not a ProblemDetails body; fall back to the status code.
        }
        catch (NotSupportedException)
        {
            // Empty or non-JSON body; fall back to the status code.
        }

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Incorrect username or password.",
            HttpStatusCode.Conflict => "An account with this email or username already exists.",
            HttpStatusCode.TooManyRequests => "Too many attempts. Please wait a few minutes and try again.",
            _ => "Something went wrong. Please try again."
        };
    }

    private sealed record ProblemResponse(string? Title, string? Detail);

    private sealed record DevCodeResponse(string? DevCode);

    private sealed record MeResponse(string? Id, string? UserName);
}
