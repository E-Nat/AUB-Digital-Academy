using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace AUBDigitalAcademy.Models.ViewModels;

public class BookEditViewModel
{
    [Required(ErrorMessage = "Course item ID is required.")]
    public int CourseItemId { get; set; }

    public int BookId { get; set; }

    [Required(ErrorMessage = "Parent Module ID is required.")]
    public int ChapterId { get; set; }

    public int CourseId { get; set; }

    [Required(ErrorMessage = "Resource / Book title is required.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Title must be between 2 and 200 characters.")]
    [Display(Name = "Resource Title")]
    public string Title { get; set; } = string.Empty;

    [Display(Name = "Upload Replacement PDF")]
    public IFormFile? BookFile { get; set; }

    [StringLength(500, ErrorMessage = "File path cannot exceed 500 characters.")]
    [Display(Name = "File Path")]
    public string FileUrl { get; set; } = string.Empty;

    [StringLength(20, ErrorMessage = "File type cannot exceed 20 characters.")]
    [Display(Name = "File Type")]
    public string FileType { get; set; } = "PDF";

    [Display(Name = "File Size (bytes)")]
    [Range(0, long.MaxValue, ErrorMessage = "File size must be positive.")]
    public long? FileSize { get; set; }

    [Required(ErrorMessage = "Position is required.")]
    [Display(Name = "Order / Position")]
    [Range(1, 1000, ErrorMessage = "Position must be a positive integer.")]
    public int Position { get; set; }
}
