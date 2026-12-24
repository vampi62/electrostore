using ElectrostoreAPI.Constants;
using ElectrostoreAPI.Validators;
using System.ComponentModel.DataAnnotations;

namespace ElectrostoreAPI.Dto;

public record ReadLedstoreFirmwareDto
{
    public int id_ledstore_firmware { get; init; }
    public required string version_ledstore_firmware { get; init; }
    public required string platform_ledstore_firmware { get; init; }
    public required string sha256_ledstore_firmware { get; init; }
    public long size_ledstore_firmware { get; init; }
    public DateTime created_at { get; init; }
    public DateTime updated_at { get; init; }
}

public record CreateLedstoreFirmwareDto
{
    [Required(ErrorMessage = "{0} is required.")]
    [MaxLength(FieldLengths.MaxFirmwareVersionLength, ErrorMessage = "{0} cannot exceed {1} characters.")]
    [RegularExpression(LedstorePlatforms.VersionPattern, ErrorMessage = LedstorePlatforms.VersionErrorMessage)]
    public required string version_ledstore_firmware { get; init; }

    [Required(ErrorMessage = "{0} is required.")]
    public required string platform_ledstore_firmware { get; init; }

    [RegularExpression("^[A-Fa-f0-9]{64}$", ErrorMessage = "{0} must be a 64 character hexadecimal SHA-256.")]
    public string? sha256_ledstore_firmware { get; init; }

    [Required(ErrorMessage = "{0} is required.")]
    [FileSize(nameof(FieldLengths.MaxFirmwareSizeMB), ErrorMessage = "{0} cannot exceed {1} MB in size.")]
    public required IFormFile firmware { get; init; }
}
