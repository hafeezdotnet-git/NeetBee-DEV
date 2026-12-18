using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using iTutor.AuthenticationService.Data;
using iTutor.AuthenticationService.Entities;
using iTutor.AuthenticationService.Models;
using iTutor.Common.Validation;

namespace iTutor.AuthenticationService.Services;

/// <summary>Admin actions on user accounts: search, lock or unlock, delete and create. Called only through the admin endpoints.</summary>
public sealed class AdminUserManagementService(
    AppDbContext db,
    IPasswordHasher<User> passwordHasher,
    ILogger<AdminUserManagementService> logger)
{
    private static readonly Regex UserNamePattern = new(@"^[a-z0-9._-]{3,64}$");

    public async Task<IReadOnlyList<AdminUserDetail>> SearchAsync(string by, string query, CancellationToken ct)
    {
        var text = (query ?? string.Empty).Trim();
        IQueryable<User> users = db.Users.AsNoTracking();

        switch (by)
        {
            case "email":
                var email = text.ToLowerInvariant();
                users = users.Where(u => u.Email == email);
                break;
            case "userid":
                if (!int.TryParse(text, out var userId)) return [];
                users = users.Where(u => u.Id == userId);
                break;
            case "mobile":
                var digits = new string(text.Where(char.IsDigit).ToArray());
                if (digits.Length == 0) return [];
                users = users.Where(u => u.MobileNumber == digits);
                break;
            default:
                return [];
        }

        return await users
            .OrderBy(u => u.Id)
            .Take(20)
            .Select(u => new AdminUserDetail(u.Id, u.UserName, u.Email, u.MobileNumber, u.IsActive, u.MustChangePassword, u.CreatedAt))
            .ToListAsync(ct);
    }

    /// <summary>Locking (active = false) also ends the user's sessions. Unlocking only lets them sign in again.</summary>
    public async Task<AuthOutcome> SetActiveAsync(int id, bool active, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return new AuthOutcome(AuthStatus.Invalid, Message: "User not found.");

        user.IsActive = active;
        if (!active)
        {
            var now = DateTime.UtcNow;
            await db.RefreshTokens
                .Where(r => r.UserId == id && r.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, now), ct);
        }
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Admin set user {UserId} active = {Active}", id, active);
        return new AuthOutcome(AuthStatus.Ok);
    }

    /// <summary>Deletes the account and its sessions. A user with other linked records cannot be deleted; lock them instead.</summary>
    public async Task<AuthOutcome> DeleteAsync(int id, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
            return new AuthOutcome(AuthStatus.Invalid, Message: "User not found.");

        try
        {
            await db.RefreshTokens.Where(r => r.UserId == id).ExecuteDeleteAsync(ct);
            db.Users.Remove(user);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(ex, "User {UserId} could not be deleted because other records refer to it", id);
            return new AuthOutcome(AuthStatus.Conflict, Message: "This user has linked records, so they cannot be deleted. Lock the account instead.");
        }

        logger.LogInformation("Admin deleted user {UserId}", id);
        return new AuthOutcome(AuthStatus.Ok);
    }

    /// <summary>Creates an active account. The temporary password must be changed at first sign-in.</summary>
    public async Task<AuthOutcome> CreateAsync(string userName, string email, string? mobileNumber, string password, CancellationToken ct)
    {
        var name = (userName ?? string.Empty).Trim().ToLowerInvariant();
        var address = (email ?? string.Empty).Trim().ToLowerInvariant();
        var digits = string.Empty;
        var mobileError = string.IsNullOrWhiteSpace(mobileNumber) ? null : ProfileRules.ValidateMobile(mobileNumber, out digits);

        if (!UserNamePattern.IsMatch(name))
            return new AuthOutcome(AuthStatus.ValidationFailed, Message: "User name must be 3 to 64 letters, numbers, dots, dashes or underscores.");
        if (!IsValidEmail(address))
            return new AuthOutcome(AuthStatus.ValidationFailed, Message: "Email address is not valid.");
        if (mobileError is not null)
            return new AuthOutcome(AuthStatus.ValidationFailed, Message: mobileError);

        var passwordError = PasswordPolicy.Validate(password);
        if (passwordError is not null)
            return new AuthOutcome(AuthStatus.ValidationFailed, Message: passwordError);

        var exists = await db.Users.AnyAsync(u => u.Email == address || u.UserName == name, ct);
        if (exists)
            return new AuthOutcome(AuthStatus.Conflict, Message: "An account with this email or user name already exists.");

        var user = new User
        {
            UserName = name,
            Email = address,
            MobileNumber = digits.Length == 0 ? null : digits,
            IsActive = true,
            MustChangePassword = true,
            CreatedAt = DateTime.UtcNow
        };
        user.PasswordHash = passwordHasher.HashPassword(user, password);
        db.Users.Add(user);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(ex, "Admin could not create user {UserName}; a duplicate was saved first", name);
            return new AuthOutcome(AuthStatus.Conflict, Message: "An account with this email or user name already exists.");
        }

        logger.LogInformation("Admin created user {UserId}", user.Id);
        return new AuthOutcome(AuthStatus.Ok);
    }

    private static bool IsValidEmail(string value)
    {
        try
        {
            var address = new MailAddress(value);
            return string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
