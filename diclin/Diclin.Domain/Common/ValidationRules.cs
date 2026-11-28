namespace Diclin.Domain.Common;

/// <summary>Shared validation rules used by the DTOs.</summary>
public static class ValidationRules
{
    /// <summary>At least 8 characters with an uppercase letter, a lowercase letter, a digit and a special character.</summary>
    public const string PasswordPattern = @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z\d]).{8,}$";

    public const string PasswordMessage =
        "Password must be at least 8 characters and contain an uppercase letter, a lowercase letter, a digit and a special character.";

    public const int PhoneMaxLength = 10;

    /// <summary>Digits only, up to 10 digits (e.g. 0791234567).</summary>
    public const string PhonePattern = @"^\d{1,10}$";

    public const string PhoneMessage = "Phone number must contain digits only, up to 10 digits.";

    public const int EmailMaxLength = 100;

    public const int NamePartMaxLength = 30;
}
