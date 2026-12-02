using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AUBDigitalAcademy.Models;

public class SystemSetting
{
    public int Id { get; set; }

    [Required]
    [StringLength(100)]
    public string SettingKey { get; set; } = string.Empty;

    [Required]
    [StringLength(1000)]
    public string SettingValue { get; set; } = string.Empty;

    [StringLength(50)]
    public string Category { get; set; } = "Portal";

    [StringLength(250)]
    public string? Description { get; set; }

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public string? UpdatedById { get; set; }

    [ForeignKey(nameof(UpdatedById))]
    public virtual User? UpdatedBy { get; set; }
}

public class SystemLookupItem
{
    public int Id { get; set; }

    [Required]
    [StringLength(50)]
    public string GroupName { get; set; } = string.Empty; // e.g., ItemTypes, ViewAnswerType

    [Required]
    [StringLength(50)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string DisplayName { get; set; } = string.Empty;

    [StringLength(250)]
    public string? Description { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}
