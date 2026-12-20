using iTutor.AuthenticationService.CaptchaService;
using AuthModels = iTutor.AuthenticationService.Models;
using AuthServices = iTutor.AuthenticationService.Services;

namespace iTutor.Web.Services;

/// <summary>
/// Three-tier mode: calls the authentication business layer directly, with no HTTP. Returns the same results and messages
/// as <see cref="GatewayClient"/>. Admin calls need no shared key here; the admin pages already require an admin sign-in.
/// </summary>
public sealed class InProcessIdentityClient(
    AuthServices.IAuthService auth,
    AuthServices.AdminUserManagementService manage,
    AuthServices.IAccessTokenReader tokens,
    CaptchaGenerator captchaGenerator,
    CaptchaValidator captcha,
    IHttpContextAccessor httpContextAccessor,
    ILogger<InProcessIdentityClient> logger) : IIdentityClient
{
    private const string SomethingWentWrong = "Something went wrong. Please try again.";
    private const string NotSignedIn = "Incorrect username or password.";
    private const string CaptchaFailed = "The CAPTCHA is incorrect or expired. Please try again.";
    private const string AdminCaptchaFailed = "The security check is incorrect or expired. Please try again.";

    private string? ClientIp => httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public Task<GatewayResult<CaptchaChallenge>> GetCaptchaAsync(CancellationToken ct)
    {
        var (id, answer, imageData) = captchaGenerator.Generate();
        captcha.Store(id, answer);
        return Task.FromResult(Ok(new CaptchaChallenge(id, imageData)));
    }

    public Task<GatewayResult<AvailabilityResult>> CheckAvailabilityAsync(string userName, string email, CancellationToken ct) =>
        RunAsync(async () =>
        {
            var result = await auth.CheckAvailabilityAsync(userName, email, ct);
            return Ok(new AvailabilityResult(result.UserNameTaken, result.EmailTaken));
        });

    public Task<GatewayResult<bool>> UpdateProfileAsync(string accessToken, ProfileInput input, CancellationToken ct) =>
        RunAsync(async () =>
        {
            if (tokens.Read(accessToken) is not { } user) return Fail<bool>(NotSignedIn);
            return Done(await auth.UpdateProfileAsync(user.Id, new AuthModels.ProfileRequest(
                input.MobileNumber, input.FirstName, input.LastName, input.Gender, input.Address, input.City, input.State, input.Pin), ct));
        });

    public Task<GatewayResult<MemberProfile>> GetProfileAsync(string accessToken, CancellationToken ct) =>
        RunAsync(async () =>
        {
            if (tokens.Read(accessToken) is not { } user) return Fail<MemberProfile>(NotSignedIn);
            var p = await auth.GetProfileAsync(user.Id, ct);
            return p is null
                ? Fail<MemberProfile>("Account not found.")
                : Ok(new MemberProfile(p.UserName, p.Email, p.MobileNumber, p.FirstName, p.LastName, p.Gender, p.Address, p.City, p.State, p.Pin));
        });

    public Task<GatewayResult<TokenResponse>> LoginAsync(string username, string password, string captchaId, string captchaAnswer, CancellationToken ct) =>
        RunAsync(async () =>
        {
            var request = new AuthModels.LoginRequest(username, password, captchaId, captchaAnswer);
            if (!RequestRules.AreMet(request)) return Fail<TokenResponse>(SomethingWentWrong);
            if (!captcha.ValidateAndConsume(captchaId, captchaAnswer)) return Fail<TokenResponse>(CaptchaFailed);
            return Session(await auth.LoginAsync(request, ClientIp, ct));
        });

    public Task<GatewayResult<TokenResponse>> RefreshAsync(string refreshToken, CancellationToken ct) =>
        RunAsync(async () =>
            RequestRules.AreMet(new AuthModels.RefreshRequest(refreshToken))
                ? Session(await auth.RefreshAsync(refreshToken, ClientIp, ct))
                : Fail<TokenResponse>(SomethingWentWrong));

    public Task<GatewayResult<CurrentUser>> MeAsync(string accessToken, CancellationToken ct) =>
        Task.FromResult(tokens.Read(accessToken) is { } user
            ? Ok(new CurrentUser(user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), user.UserName))
            : Fail<CurrentUser>("Unexpected response from the sign-in service."));

    public Task<GatewayResult<bool>> RegisterAsync(string userName, string email, string password, CancellationToken ct) =>
        RunAsync(async () =>
        {
            var request = new AuthModels.RegisterRequest(userName, email, password);
            return RequestRules.AreMet(request) ? Done(await auth.RegisterAsync(request, ct)) : Fail<bool>(SomethingWentWrong);
        });

    public Task<GatewayResult<TokenResponse>> GoogleSignInAsync(string accessToken, CancellationToken ct) =>
        RunAsync(async () =>
            RequestRules.AreMet(new AuthModels.GoogleSignInRequest(accessToken))
                ? Session(await auth.GoogleSignInAsync(accessToken, ClientIp, ct))
                : Fail<TokenResponse>(SomethingWentWrong));

    public Task<GatewayResult<string?>> RequestEmailCodeAsync(string email, string captchaId, string captchaAnswer, CancellationToken ct) =>
        RunAsync(async () =>
        {
            if (!RequestRules.AreMet(new AuthModels.EmailCodeRequest(email, captchaId, captchaAnswer))) return Fail<string?>(SomethingWentWrong);
            if (!captcha.ValidateAndConsume(captchaId, captchaAnswer)) return Fail<string?>(CaptchaFailed);
            return CodeSent(await auth.RequestEmailCodeAsync(email, ct));
        });

    public Task<GatewayResult<TokenResponse>> VerifyEmailCodeAsync(string email, string code, CancellationToken ct) =>
        RunAsync(async () =>
            RequestRules.AreMet(new AuthModels.VerifyCodeRequest(email, code))
                ? Session(await auth.VerifyEmailCodeAsync(email, code, ClientIp, ct))
                : Fail<TokenResponse>(SomethingWentWrong));

    public Task<GatewayResult<string?>> RequestPasswordResetAsync(string email, string captchaId, string captchaAnswer, CancellationToken ct) =>
        RunAsync(async () =>
        {
            if (!RequestRules.AreMet(new AuthModels.ForgotPasswordRequest(email, captchaId, captchaAnswer))) return Fail<string?>(SomethingWentWrong);
            if (!captcha.ValidateAndConsume(captchaId, captchaAnswer)) return Fail<string?>(CaptchaFailed);

            // Always reported as sent, so the page does not reveal whether the address has an account.
            var outcome = await auth.RequestPasswordResetAsync(email, ct);
            return Ok<string?>(outcome.DevCode);
        });

    public Task<GatewayResult<bool>> ResetPasswordAsync(string email, string code, string newPassword, CancellationToken ct) =>
        RunAsync(async () =>
            RequestRules.AreMet(new AuthModels.ResetPasswordRequest(email, code, newPassword))
                ? Done(await auth.ResetPasswordAsync(email, code, newPassword, ct))
                : Fail<bool>(SomethingWentWrong));

    public Task<GatewayResult<string?>> RequestRegistrationCodeAsync(string userName, string email, string password, string captchaId, string captchaAnswer, CancellationToken ct) =>
        RunAsync(async () =>
        {
            var request = new AuthModels.RegisterRequest(userName, email, password, captchaId, captchaAnswer);
            if (!RequestRules.AreMet(request)) return Fail<string?>(SomethingWentWrong);
            if (!captcha.ValidateAndConsume(captchaId, captchaAnswer)) return Fail<string?>(CaptchaFailed);
            return CodeSent(await auth.RequestRegistrationCodeAsync(request, ct));
        });

    public Task<GatewayResult<TokenResponse>> VerifyRegistrationAsync(string email, string code, CancellationToken ct) =>
        RunAsync(async () =>
            RequestRules.AreMet(new AuthModels.VerifyCodeRequest(email, code))
                ? Session(await auth.VerifyRegistrationAsync(email, code, ClientIp, ct))
                : Fail<TokenResponse>(SomethingWentWrong));

    /// <summary>Best effort, as with the gateway: the local cookie is cleared even when the token cannot be revoked.</summary>
    public async Task LogoutAsync(string refreshToken, CancellationToken ct)
    {
        if (!RequestRules.AreMet(new AuthModels.RefreshRequest(refreshToken))) return;
        try
        {
            await auth.LogoutAsync(refreshToken, ClientIp, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "The refresh token could not be revoked at sign-out");
        }
    }

    public Task<GatewayResult<TokenResponse>> ChangePasswordAsync(string accessToken, string currentPassword, string newPassword, CancellationToken ct) =>
        RunAsync(async () =>
        {
            if (tokens.Read(accessToken) is not { } user) return Fail<TokenResponse>(NotSignedIn);
            return RequestRules.AreMet(new AuthModels.ChangePasswordRequest(currentPassword, newPassword))
                ? Session(await auth.ChangePasswordAsync(user.Id, currentPassword, newPassword, ct))
                : Fail<TokenResponse>(SomethingWentWrong);
        });

    public Task<GatewayResult<IReadOnlyList<AdminUserMatch>>> AdminSearchUsersAsync(string query, CancellationToken ct) =>
        RunAsync(async () =>
        {
            if (!RequestRules.AreMet(new AuthModels.AdminUserSearchRequest(query))) return Fail<IReadOnlyList<AdminUserMatch>>(SomethingWentWrong);
            var users = await auth.SearchUsersAsync(query, ct);
            return Ok<IReadOnlyList<AdminUserMatch>>(users
                .Select(u => new AdminUserMatch(u.Id, u.UserName, u.Email, u.MobileNumber, u.IsActive, u.MustChangePassword)).ToList());
        });

    public Task<GatewayResult<IReadOnlyList<ManagedUser>>> ManageSearchAsync(string by, string query, CancellationToken ct) =>
        RunAsync(async () =>
        {
            if (!RequestRules.AreMet(new AuthModels.AdminManageSearchRequest(by, query))) return Fail<IReadOnlyList<ManagedUser>>(SomethingWentWrong);
            var users = await manage.SearchAsync(by, query, ct);
            return Ok<IReadOnlyList<ManagedUser>>(users
                .Select(u => new ManagedUser(u.Id, u.UserName, u.Email, u.MobileNumber, u.IsActive, u.MustChangePassword, u.CreatedAt)).ToList());
        });

    public Task<GatewayResult<bool>> ManageSetActiveAsync(int userId, bool active, CancellationToken ct) =>
        RunAsync(async () => Done(await manage.SetActiveAsync(userId, active, ct)));

    public Task<GatewayResult<bool>> ManageDeleteAsync(int userId, CancellationToken ct) =>
        RunAsync(async () => Done(await manage.DeleteAsync(userId, ct)));

    public Task<GatewayResult<bool>> ManageCreateAsync(string userName, string email, string? mobileNumber, string password, CancellationToken ct) =>
        RunAsync(async () =>
            RequestRules.AreMet(new AuthModels.AdminCreateUserRequest(userName, email, mobileNumber, password))
                ? Done(await manage.CreateAsync(userName, email, mobileNumber, password, ct))
                : Fail<bool>(SomethingWentWrong));

    public Task<GatewayResult<bool>> VerifyAdminCaptchaAsync(string captchaId, string captchaAnswer, CancellationToken ct) =>
        Task.FromResult(captcha.ValidateAndConsume(captchaId, captchaAnswer) ? Ok(true) : Fail<bool>(AdminCaptchaFailed));

    public Task<GatewayResult<bool>> AdminResetPasswordAsync(int userId, string newPassword, CancellationToken ct) =>
        RunAsync(async () =>
            RequestRules.AreMet(new AuthModels.AdminResetPasswordRequest(newPassword))
                ? Done(await auth.AdminResetPasswordAsync(userId, newPassword, ct))
                : Fail<bool>(SomethingWentWrong));

    /// <summary>Turns an unexpected error into a failed result, as the gateway client does for a 500 response.</summary>
    private async Task<GatewayResult<T>> RunAsync<T>(Func<Task<GatewayResult<T>>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "An account operation failed");
            return Fail<T>(SomethingWentWrong);
        }
    }

    private static GatewayResult<T> Ok<T>(T value) => new(true, value, null);

    private static GatewayResult<T> Fail<T>(string? message) =>
        new(false, default, string.IsNullOrWhiteSpace(message) ? SomethingWentWrong : message);

    private static GatewayResult<bool> Done(AuthModels.AuthOutcome outcome) =>
        outcome.Status == AuthModels.AuthStatus.Ok ? Ok(true) : Fail<bool>(outcome.Message);

    private static GatewayResult<string?> CodeSent(AuthModels.AuthOutcome outcome) =>
        outcome.Status == AuthModels.AuthStatus.Ok ? Ok<string?>(outcome.DevCode) : Fail<string?>(outcome.Message);

    private static GatewayResult<TokenResponse> Session(AuthModels.AuthOutcome outcome) =>
        outcome.Tokens is { } t
            ? Ok(new TokenResponse(t.AccessToken, t.RefreshToken, t.TokenType, t.ExpiresIn, t.MustChangePassword, t.ProfileRequired))
            : Fail<TokenResponse>(outcome.Message);
}
