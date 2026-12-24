using ElectrostoreAPI.Constants;
using ElectrostoreAPI.Enums;
using ElectrostoreAPI.Validators;
using System.ComponentModel.DataAnnotations;

namespace ElectrostoreAPI.Dto;

public record ReadStoreDto
{
    public int id_store { get; init; }
    public required string name_store { get; init; }
    public int xlength_store { get; init; }
    public int ylength_store { get; init; }
    public StorePositionMode position_mode_store { get; init; }
    public required string mqtt_name_store { get; init; }
    public string? mqtt_password_store { get; init; }
    public DateTime? mqtt_last_seen_store { get; init; }
    public bool is_mqtt_connected_store { get; init; }
    public string? ledstore_version_store { get; init; }
    public string? ledstore_platform_store { get; init; }
    public string? ota_version_store { get; init; }
    public DateTime? ota_expires_at_store { get; init; }
    public int? id_zone { get; init; }
    public int? xmin_store { get; init; }
    public int? ymin_store { get; init; }
    public int? xmax_store { get; init; }
    public int? ymax_store { get; init; }
    public DateTime created_at { get; init; }
    public DateTime updated_at { get; init; }
}
public record ReadExtendedStoreDto : ReadStoreDto
{
    public int boxs_count { get; init; }
    public int leds_count { get; init; }
    public int stores_tags_count { get; init; }
    public IEnumerable<ReadBoxDto>? boxs { get; init; }
    public IEnumerable<ReadLedDto>? leds { get; init; }
    public IEnumerable<ReadStoreTagDto>? stores_tags { get; init; }
    public ReadZoneDto? zone { get; init; }
}

public record CreateStoreDto
{
    [Required(ErrorMessage = "{0} is required.")]
    [MaxLength(FieldLengths.MaxNameLength, ErrorMessage = "{0} cannot exceed {1} characters")]
    public required string name_store { get; init; }

    [Required(ErrorMessage = "{0} is required.")]
    [Range(1, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public required int xlength_store { get; init; }

    [Required(ErrorMessage = "{0} is required.")]
    [Range(1, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public required int ylength_store { get; init; }

    [Range(0, (int)StorePositionMode.Border, ErrorMessage = "{0} must be a valid position mode, between {1} and {2}.")]
    public StorePositionMode position_mode_store { get; init; } = StorePositionMode.Grid;

    [Required(ErrorMessage = "{0} is required.")]
    [MaxLength(FieldLengths.MaxNameLength, ErrorMessage = "{0} cannot exceed {1} characters.")]
    [RegularExpression(MqttNaming.NamePattern, ErrorMessage = MqttNaming.NameErrorMessage)]
    public required string mqtt_name_store { get; init; }

    public int? id_zone { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public int? xmin_store { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public int? ymin_store { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public int? xmax_store { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public int? ymax_store { get; init; }
}

public record UpdateStoreDto
{
    [MaxLength(FieldLengths.MaxNameLength, ErrorMessage = "{0} cannot exceed {1} characters.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    public string? name_store { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public int? xlength_store { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public int? ylength_store { get; init; }

    [Range(0, (int)StorePositionMode.Border, ErrorMessage = "{0} must be a valid position mode, between {1} and {2}.")]
    public StorePositionMode? position_mode_store { get; init; }

    [MaxLength(FieldLengths.MaxNameLength, ErrorMessage = "{0} cannot exceed {1} characters.")]
    [OptionalNotEmpty(ErrorMessage = "{0} cannot be empty or whitespace.")]
    [RegularExpression(MqttNaming.NamePattern, ErrorMessage = MqttNaming.NameErrorMessage)]
    public string? mqtt_name_store { get; init; }

    public bool? reset_mqtt_password_store { get; init; }

    public int? id_zone { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public int? xmin_store { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public int? ymin_store { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public int? xmax_store { get; init; }

    [Range(0, int.MaxValue, ErrorMessage = "{0} must be greater than or equal to {1}, and less than or equal to {2}.")]
    public int? ymax_store { get; init; }

    public bool? unset_zone_store { get; init; }
}

public record ReadStoreCompleteDto
{
    public required ReadStoreDto store { get; init; }
    public ReadBulkDto<ReadLedDto>? leds { get; init; }
    public ReadBulkDto<ReadBoxDto>? boxs { get; init; }
}
public record CreateStoreCompleteDto
{
    public required CreateStoreDto store { get; init; }
    public IEnumerable<CreateBoxByStoreDto>? boxs { get; init; }
    public IEnumerable<CreateLedByStoreDto>? leds { get; init; }
}

public record UpdateStoreCompleteDto
{
    public required UpdateStoreDto store { get; init; }
    public IEnumerable<UpdateBulkBoxByStoreDto>? boxs { get; init; }
    public IEnumerable<UpdateBulkLedByStoreDto>? leds { get; init; }
}

public record UpdateStoreMqttStatusDto
{
    public required bool is_mqtt_connected_store { get; init; }

    public string? ledstore_version_store { get; init; }

    public string? ledstore_platform_store { get; init; }
}

public record RequestStoreUpdateDto
{
    [Required(ErrorMessage = "{0} is required.")]
    [MaxLength(FieldLengths.MaxFirmwareVersionLength, ErrorMessage = "{0} cannot exceed {1} characters.")]
    [RegularExpression(LedstorePlatforms.VersionPattern, ErrorMessage = LedstorePlatforms.VersionErrorMessage)]
    public required string version { get; init; }
}

public record ReadStoreUpdateDto
{
    public int id_store { get; init; }
    public required string version { get; init; }
    public required string platform { get; init; }
    public DateTime expires_at { get; init; }
}