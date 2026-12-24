using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ElectrostoreAPI.Constants;
using ElectrostoreAPI.Enums;

namespace ElectrostoreAPI.Models;

public class Stores : BaseEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int id_store { get; set; }

    [MaxLength(FieldLengths.MaxNameLength)]
    public required string name_store { get; set; }

    public int xlength_store { get; set; }

    public int ylength_store { get; set; }

    public StorePositionMode position_mode_store { get; set; } = StorePositionMode.Grid;

    [MaxLength(FieldLengths.MaxNameLength)]
    public required string mqtt_name_store { get; set; }

    [Required]
    [Column(TypeName = "varbinary(512)")]
    public byte[] mqtt_password_store { get; set; } = new byte[512];

    [Required]
    [Column(TypeName = "varbinary(16)")]
    public byte[] mqtt_password_encryption_iv_store { get; set; } = new byte[16];

    [Required]
    [Column(TypeName = "varbinary(16)")]
    public byte[] mqtt_password_encryption_tag_store { get; set; } = new byte[16];
    public bool is_mqtt_connected_store { get; set; } = false;

    public DateTime? mqtt_last_seen_store { get; set; }

    [MaxLength(FieldLengths.MaxFirmwareVersionLength)]
    public string? ledstore_version_store { get; set; }

    [MaxLength(FieldLengths.MaxFirmwarePlatformLength)]
    public string? ledstore_platform_store { get; set; }

    [MaxLength(FieldLengths.MaxFirmwareVersionLength)]
    public string? ota_version_store { get; set; }

    [MaxLength(64)]
    public string? ota_code_hash_store { get; set; }

    public DateTime? ota_expires_at_store { get; set; }

    public int? id_zone { get; set; }
    [ForeignKey("id_zone")]
    public Zones? Zone { get; set; }

    public int? xmin_store { get; set; }

    public int? ymin_store { get; set; }

    public int? xmax_store { get; set; }

    public int? ymax_store { get; set; }

    public ICollection<Boxs> Boxs { get; set; } = new List<Boxs>();
    public ICollection<Leds> Leds { get; set; } = new List<Leds>();
    public ICollection<StoresTags> StoresTags { get; set; } = new List<StoresTags>();
}