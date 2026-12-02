using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AUBDigitalAcademy.Models.Enums;

namespace AUBDigitalAcademy.Models;

public class CourseSchedule
{
    public int Id { get; set; }

    public int CourseId { get; set; }

    [ForeignKey(nameof(CourseId))]
    public virtual Course Course { get; set; } = null!;

    public ScheduleSessionType SessionType { get; set; } = ScheduleSessionType.Lecture;

    public DayOfWeek DayOfWeek { get; set; } = DayOfWeek.Monday;

    public TimeSpan StartTime { get; set; }

    public TimeSpan EndTime { get; set; }

    [Required]
    [StringLength(120)]
    public string RoomOrLink { get; set; } = string.Empty;

    [StringLength(250)]
    public string? Notes { get; set; }

    public DateTime? SpecificDate { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
