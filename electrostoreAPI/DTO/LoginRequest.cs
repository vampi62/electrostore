using ElectrostoreAPI.Constants;
using ElectrostoreAPI.Validators;
using System.ComponentModel.DataAnnotations;

namespace ElectrostoreAPI.Dto;

public record LoginRequest
{
    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public required string email { get; set; }

    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public required string password { get; set; }
}

public record ForgotPasswordRequest
{
    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public required string email { get; set; }
}

public record ResetPasswordRequest
{
    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public required string email { get; set; }

    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public required string token { get; set; }

    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.ErrorMessage)]
    [MaxUtf8Bytes(PasswordRules.MaxBytes, ErrorMessage = PasswordRules.MaxBytesErrorMessage)]
    public required string password { get; set; }
}

public record ResendVerificationRequest
{
    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public required string email { get; set; }
}

public record VerifyEmailRequest
{
    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public required string email { get; set; }

    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public required string token { get; set; }
}

public record SsoLoginRequest
{
    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public required string code { get; set; }

    [Required(ErrorMessage = "{0} is required.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public required string state { get; set; }
}