using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>
/// Accounts and sign-in, as the web pages need them. <see cref="GatewayClient"/> calls the authentication service through
/// the gateway; <see cref="InProcessIdentityClient"/> calls the business layer directly (three-tier mode).
/// </summary>
public interface IIdentityClient
{
    Task<GatewayResult<CaptchaChallenge>> GetCaptchaAsync(CancellationToken ct);
    Task<GatewayResult<AvailabilityResult>> CheckAvailabilityAsync(string userName, string email, CancellationToken ct);
    Task<GatewayResult<bool>> UpdateProfileAsync(string accessToken, ProfileInput input, CancellationToken ct);
    /// <summary>The signed-in member's own saved details (the account comes from the access token).</summary>
    Task<GatewayResult<MemberProfile>> GetProfileAsync(string accessToken, CancellationToken ct);
    Task<GatewayResult<TokenResponse>> LoginAsync(string username, string password, string captchaId, string captchaAnswer, CancellationToken ct);
    Task<GatewayResult<TokenResponse>> RefreshAsync(string refreshToken, CancellationToken ct);
    Task<GatewayResult<CurrentUser>> MeAsync(string accessToken, CancellationToken ct);
    Task<GatewayResult<bool>> RegisterAsync(string userName, string email, string password, CancellationToken ct);
    Task<GatewayResult<TokenResponse>> GoogleSignInAsync(string accessToken, CancellationToken ct);
    Task<GatewayResult<string?>> RequestEmailCodeAsync(string email, string captchaId, string captchaAnswer, CancellationToken ct);
    Task<GatewayResult<TokenResponse>> VerifyEmailCodeAsync(string email, string code, CancellationToken ct);
    Task<GatewayResult<string?>> RequestPasswordResetAsync(string email, string captchaId, string captchaAnswer, CancellationToken ct);
    Task<GatewayResult<bool>> ResetPasswordAsync(string email, string code, string newPassword, CancellationToken ct);
    Task<GatewayResult<string?>> RequestRegistrationCodeAsync(string userName, string email, string password, string captchaId, string captchaAnswer, CancellationToken ct);
    Task<GatewayResult<TokenResponse>> VerifyRegistrationAsync(string email, string code, CancellationToken ct);
    Task LogoutAsync(string refreshToken, CancellationToken ct);
    Task<GatewayResult<TokenResponse>> ChangePasswordAsync(string accessToken, string currentPassword, string newPassword, CancellationToken ct);

    Task<GatewayResult<IReadOnlyList<AdminUserMatch>>> AdminSearchUsersAsync(string query, CancellationToken ct);
    Task<GatewayResult<IReadOnlyList<ManagedUser>>> ManageSearchAsync(string by, string query, CancellationToken ct);
    Task<GatewayResult<bool>> ManageSetActiveAsync(int userId, bool active, CancellationToken ct);
    Task<GatewayResult<bool>> ManageDeleteAsync(int userId, CancellationToken ct);
    Task<GatewayResult<bool>> ManageCreateAsync(string userName, string email, string? mobileNumber, string password, CancellationToken ct);
    Task<GatewayResult<bool>> VerifyAdminCaptchaAsync(string captchaId, string captchaAnswer, CancellationToken ct);
    Task<GatewayResult<bool>> AdminResetPasswordAsync(int userId, string newPassword, CancellationToken ct);
}

/// <summary>
/// Voice Q&amp;A and speech for the signed-in user. Calls throw <see cref="HttpRequestException"/> when the data
/// cannot be read, in both implementations, so the pages handle failure the same way.
/// </summary>
public interface ITutorialClient
{
    Task<TutorialMeta> GetMetaAsync(string accessToken, CancellationToken cancellationToken);
    Task<IReadOnlyList<int>> GetYearsAsync(string accessToken, CancellationToken cancellationToken);
    Task<VoiceQuestionsPage> GetQuestionsAsync(string accessToken, VoiceQaFilter filter, int page, int? pageSize, CancellationToken cancellationToken);
    Task<(int LastHeardNumber, int Total)?> GetProgressAsync(string accessToken, VoiceQaFilter filter, CancellationToken cancellationToken);
    Task SaveProgressAsync(string accessToken, VoiceQaFilter filter, int questionId, CancellationToken cancellationToken);
    Task ResetProgressAsync(string accessToken, VoiceQaFilter filter, CancellationToken cancellationToken);
    Task<SpeechResult> SpeakAsync(string accessToken, string text, string voice, double rate, CancellationToken cancellationToken);
}

/// <summary>Sends one email to many recipients.</summary>
public interface IEmailDeliveryClient
{
    Task<EmailSendResult> SendAsync(IReadOnlyList<string> recipients, string subject, string htmlBody, CancellationToken ct);
}
