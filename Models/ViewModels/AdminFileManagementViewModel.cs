namespace AUBDigitalAcademy.Models.ViewModels;

public class AdminFileItemViewModel
{
    public int Id { get; set; }
    public int SubmissionId { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoragePath { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public DateTime UploadedAt { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string StudentEmail { get; set; } = string.Empty;
    public int AssignmentId { get; set; }
    public string AssignmentTitle { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? DeletedByName { get; set; }
    public string? DeletionReason { get; set; }
    public DateTime? RestoredAt { get; set; }
    public string? RestoredByName { get; set; }
}

public class AdminFileManagementViewModel
{
    public List<AdminFileItemViewModel> Files { get; set; } = new();
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalFilesCount { get; set; }
    public int ActiveFilesCount { get; set; }
    public int SoftDeletedFilesCount { get; set; }
    public long TotalStorageBytes { get; set; }

    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling((double)TotalFilesCount / PageSize)) : 1;
    public bool HasPreviousPage => Page > 1;
    public bool HasNextPage => Page < TotalPages;
}
