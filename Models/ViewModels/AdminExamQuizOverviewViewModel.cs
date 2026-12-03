namespace AUBDigitalAcademy.Models.ViewModels;

public class ExamCourseFilterOptionViewModel
{
    public int CourseId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
}

public class AdminExamQuizItemViewModel
{
    public int QuizId { get; set; }
    public int CourseItemId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ChapterTitle { get; set; } = string.Empty;
    public int CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public bool IsPublished { get; set; }
    public int TimeLimitMinutes { get; set; }
    public int MaxAttempts { get; set; }
    public double PassingScore { get; set; }
    public int QuestionsCount { get; set; }
    public int SubmissionsCount { get; set; }
    public int PassedCount { get; set; }
    public int PendingGradingCount { get; set; }
    public double AverageScore { get; set; }
    public int PassRatePercent => SubmissionsCount > 0 ? (int)Math.Round((double)PassedCount / SubmissionsCount * 100) : 0;
}

public class AdminExamQuizOverviewViewModel
{
    public int TotalQuizzes { get; set; }
    public int PublishedQuizzes { get; set; }
    public int DraftQuizzes { get; set; }
    public int NeedsGradingQuizzes { get; set; }
    public int TotalQuestions { get; set; }
    public int TotalSubmissions { get; set; }
    public int PendingManualGradingCount { get; set; }
    public int OverallPassRatePercent { get; set; }

    public string? Search { get; set; }
    public int? CourseId { get; set; }
    public string SelectedStatus { get; set; } = "All"; // All | Published | Draft | NeedsGrading
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int FilteredTotalCount { get; set; }

    public List<ExamCourseFilterOptionViewModel> AvailableCourses { get; set; } = new();
    public List<AdminExamQuizItemViewModel> Items { get; set; } = new();
}
