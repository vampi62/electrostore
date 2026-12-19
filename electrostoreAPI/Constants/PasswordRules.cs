namespace ElectrostoreAPI.Constants;

/// <summary>
/// Complexity rule applied when a user password is <b>chosen</b> (account creation, password change or reset).
/// It is deliberately not applied at login, where existing passwords must keep working.
/// </summary>
public static class PasswordRules
{
    public const string Pattern = @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).{8,}$";
    public const string ErrorMessage = "{0} must contain a number and a special character and a uppercase letter and a lowercase letter and if it's at least 8 characters long";
}
