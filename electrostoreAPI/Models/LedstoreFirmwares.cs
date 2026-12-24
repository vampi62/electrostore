using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ElectrostoreAPI.Constants;

namespace ElectrostoreAPI.Models;

public class LedstoreFirmwares : BaseEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int id_ledstore_firmware { get; set; }

    [MaxLength(FieldLengths.MaxFirmwareVersionLength)]
    public required string version_ledstore_firmware { get; set; }

    [MaxLength(FieldLengths.MaxFirmwarePlatformLength)]
    public required string platform_ledstore_firmware { get; set; }

    [MaxLength(64)]
    public required string sha256_ledstore_firmware { get; set; }

    public long size_ledstore_firmware { get; set; }

    [MaxLength(FieldLengths.MaxUrlFileLength)]
    public required string url_ledstore_firmware { get; set; }
}
