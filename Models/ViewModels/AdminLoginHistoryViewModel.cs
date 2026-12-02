namespace AUBDigitalAcademy.Models.ViewModels;

public class AdminLoginHistoryItemViewModel
{
    public int Id { get; set; }
    public string? UserId { get; set; }
    public string UserDisplayName { get; set; } = string.Empty;
    public string? UserEmail { get; set; }
    public string? UserUniversityId { get; set; }
    public string AttemptedIdentifier { get; set; } = string.Empty;
    public string LoginMethod { get; set; } = string.Empty;
    public bool IsSuccess { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? FailureReason { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public DateTime AttemptedAtUtc { get; set; }
}

public class AdminLoginHistoryViewModel
{
    public List<AdminLoginHistoryItemViewModel> Items { get; set; } = new();
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int FilteredTotalCount { get; set; }
    public int TotalAttemptsCount { get; set; }
    public int SuccessfulLoginsCount { get; set; }
    public int FailedAttemptsCount { get; set; }
    public int Last24HoursCount { get; set; }

    public string? Search { get; set; }
    public bool? IsSuccess { get; set; }
    public string? Method { get; set; }
    public List<string> AvailableMethods { get; set; } = new();

    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling((double)FilteredTotalCount / PageSize)) : 1;
    public bool HasPreviousPage => Page > 1;
    public bool HasNextPage => Page < TotalPages;
}
