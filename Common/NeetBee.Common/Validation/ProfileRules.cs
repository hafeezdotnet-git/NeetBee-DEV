using System.Linq;
using System.Text.RegularExpressions;

namespace iTutor.Common.Validation;

/// <summary>
/// Validation rules for the details a user gives about themselves (mobile number, names, address, PIN).
/// Shared by the web app and the authentication service so the browser, the web app and the service
/// all accept and reject the same values.
/// </summary>
public static partial class ProfileRules
{
    /// <summary>Indian mobile number: exactly 10 digits, starting with 6, 7, 8 or 9.</summary>
    public const string MobilePattern = "^[6-9][0-9]{9}$";

    /// <summary>Indian PIN code: exactly 6 digits, not starting with 0.</summary>
    public const string PinPattern = "^[1-9][0-9]{5}$";

    public const int NameMaxLength = 50;
    public const int PlaceMaxLength = 100;
    public const int AddressMinLength = 5;
    public const int AddressMaxLength = 300;

    /// <summary>
    /// Checks a mobile number. Spaces and dashes are ignored ("98765 43210" is accepted); anything else
    /// that is not a digit, including a +91 or 0 prefix, is rejected. Returns null when the number is
    /// valid, with <paramref name="mobile"/> set to the 10 digits to store; otherwise the error message.
    /// </summary>
    public static string? ValidateMobile(string? input, out string mobile)
    {
        mobile = string.Empty;
        var value = (input ?? string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty);

        if (value.Length == 0) return "Enter your mobile number.";
        if (!value.All(char.IsAsciiDigit)) return "Mobile number can contain digits only (no +91, letters or symbols).";
        if (value.Length != 10) return "Mobile number must be exactly 10 digits.";
        if (value[0] is < '6' or > '9') return "Enter a valid mobile number starting with 6, 7, 8 or 9.";
        if (value.Distinct().Count() == 1) return "Enter a valid mobile number.";

        mobile = value;
        return null;
    }

    /// <summary>True when <paramref name="mobile"/> is a valid 10-digit mobile number as stored.</summary>
    public static bool IsValidMobile(string? mobile) =>
        mobile is not null && ValidateMobile(mobile, out var digits) is null && digits == mobile;

    /// <summary>Checks a first or last name: letters, spaces, dots, apostrophes and hyphens, starting with a letter.</summary>
    public static string? ValidateName(string? input, string label, out string name)
    {
        name = CollapseSpaces(input);
        if (name.Length == 0) return $"Enter your {label}.";
        if (name.Length > NameMaxLength) return $"{Capitalise(label)} can be at most {NameMaxLength} characters.";
        if (!NamePattern().IsMatch(name)) return $"{Capitalise(label)} can contain letters, spaces, dots, apostrophes and hyphens only.";
        return null;
    }

    /// <summary>Checks a city or state name: letters, spaces, dots, apostrophes, hyphens and brackets.</summary>
    public static string? ValidatePlace(string? input, string label, out string place)
    {
        place = CollapseSpaces(input);
        if (place.Length == 0) return $"Enter your {label}.";
        if (place.Length is < 2 || place.Length > PlaceMaxLength) return $"Enter a valid {label} (2 to {PlaceMaxLength} characters).";
        if (!PlacePattern().IsMatch(place)) return $"{Capitalise(label)} can contain letters, spaces, dots, hyphens and brackets only.";
        return null;
    }

    /// <summary>Checks an address: 5 to 300 characters, including at least one letter, with no angle brackets.</summary>
    public static string? ValidateAddress(string? input, out string address)
    {
        address = CollapseSpaces(input);
        if (address.Length == 0) return "Enter your address.";
        if (address.Length < AddressMinLength || address.Length > AddressMaxLength)
            return $"Address must be {AddressMinLength} to {AddressMaxLength} characters.";
        if (!address.Any(char.IsLetter)) return "Enter a valid address.";
        if (address.IndexOfAny(['<', '>']) >= 0) return "Address cannot contain < or >.";
        return null;
    }

    /// <summary>Checks a PIN code: exactly 6 digits, not starting with 0. Spaces are ignored.</summary>
    public static string? ValidatePin(string? input, out string pin)
    {
        pin = (input ?? string.Empty).Replace(" ", string.Empty);
        if (pin.Length == 0) return "Enter your PIN code.";
        if (!PinRegex().IsMatch(pin)) return "Enter a valid 6-digit PIN code (it cannot start with 0).";
        return null;
    }

    private static string CollapseSpaces(string? value) => WhiteSpace().Replace((value ?? string.Empty).Trim(), " ");

    private static string Capitalise(string label) => label.Length == 0 ? label : char.ToUpperInvariant(label[0]) + label[1..];

    [GeneratedRegex(@"^\p{L}[\p{L}\p{M} .'-]*$")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^\p{L}[\p{L}\p{M} .'()-]*$")]
    private static partial Regex PlacePattern();

    [GeneratedRegex(PinPattern)]
    private static partial Regex PinRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();
}
