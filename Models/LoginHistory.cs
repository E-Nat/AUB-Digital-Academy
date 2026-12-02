using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AUBDigitalAcademy.Models;

/// <summary>
/// Audit record for authentication attempts across Web, Google OAuth, Telegram 2FA, and API JWT flows.
/// </summary>
public class LoginHistory
{
    public int Id { get; set; }

    public string? UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public virtual User? User { get; set; }

    [StringLength(256)]
    public string AttemptedIdentifier { get; set; } = string.Empty;

    [Required]
    [StringLength(50)]
    public string LoginMethod { get; set; } = string.Empty;

    public bool IsSuccess { get; set; }

    [Required]
    [StringLength(100)]
    public string Status { get; set; } = string.Empty;

    [StringLength(250)]
    public string? FailureReason { get; set; }

    [StringLength(64)]
    public string? IpAddress { get; set; }

    [StringLength(512)]
    public string? UserAgent { get; set; }

    public DateTime AttemptedAtUtc { get; set; } = DateTime.UtcNow;
}
