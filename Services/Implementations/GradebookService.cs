using Microsoft.EntityFrameworkCore;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;

namespace AUBDigitalAcademy.Services.Implementations;

public class GradebookService : IGradebookService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<GradebookService> _logger;

    public GradebookService(
        ApplicationDbContext context,
        ILogger<GradebookService> logger)
    {
        _context = context;
        _logger = logger;
    }
    // =========================================================================
    // PHASE 4 — STUDENT GRADEBOOK
    // =========================================================================

    public async Task<StudentGradesViewModel> GetStudentGradesAsync(string studentId, int? courseId = null)
    {
        var student = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == studentId);
        var viewModel = new StudentGradesViewModel
        {
            StudentId = studentId,
            StudentName = student?.FullName ?? student?.UserName ?? "Student",
            UniversityId = student?.UniversityId,
            StudentEmail = student?.Email ?? "",
            Avatar = student?.Avatar,
            SelectedCourseId = courseId
        };

        // Load enrolled courses
        var enrollments = await _context.Enrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId)
            .Include(e => e.Course)
            .OrderBy(e => e.Course.Code)
            .ToListAsync();

        viewModel.EnrolledCourses = enrollments.Select(e => new StudentGradeCourseOptionViewModel
        {
            CourseId = e.CourseId,
            Code = e.Course.Code,
            Title = e.Course.Title
        }).ToList();

        var enrolledCourseIds = enrollments.Select(e => e.CourseId).ToList();
        if (!enrolledCourseIds.Any())
        {
            return viewModel;
        }

        var targetCourseIds = courseId.HasValue && courseId.Value > 0 && enrolledCourseIds.Contains(courseId.Value)
            ? new List<int> { courseId.Value }
            : enrolledCourseIds;

        // Load assignments for target courses
        var assignments = await _context.Assignments
            .AsNoTracking()
            .Where(a => targetCourseIds.Contains(a.CourseItem.Chapter.CourseId))
            .Include(a => a.CourseItem)
                .ThenInclude(ci => ci.Chapter)
                    .ThenInclude(ch => ch.Course)
            .Include(a => a.Submissions.Where(s => s.StudentId == studentId))
                .ThenInclude(s => s.GradedBy)
            .ToListAsync();

        foreach (var a in assignments)
        {
            var latestSub = a.Submissions.FirstOrDefault(s => s.IsLatest)
                ?? a.Submissions.OrderByDescending(s => s.AttemptNumber).FirstOrDefault();

            bool isCompleted = latestSub != null && latestSub.Status == SubmissionStatus.Graded;
            double? score = latestSub?.Score;
            double maxScore = a.MaxScore > 0 ? a.MaxScore : 100.0;
            bool isPassed = score.HasValue && (score.Value / maxScore) >= 0.5; // 50% threshold

            string statusDisplay = "Not Submitted";
            if (latestSub != null)
            {
                statusDisplay = latestSub.Status switch
                {
                    SubmissionStatus.Graded => isPassed ? "Passed" : "Needs Improvement",
                    SubmissionStatus.Submitted => "Submitted",
                    SubmissionStatus.Late => "Submitted Late",
                    _ => latestSub.Status.ToString()
                };
            }

            viewModel.GradeItems.Add(new StudentGradeItemViewModel
            {
                CourseId = a.CourseItem.Chapter.CourseId,
                CourseCode = a.CourseItem.Chapter.Course.Code,
                CourseTitle = a.CourseItem.Chapter.Course.Title,
                AssessmentId = a.Id,
                CourseItemId = a.CourseItemId,
                AssessmentTitle = a.CourseItem.Title,
                AssessmentType = "Assignment",
                Score = score,
                MaxScore = maxScore,
                IsPassed = isPassed,
                IsCompleted = isCompleted,
                StatusDisplay = statusDisplay,
                Date = latestSub?.SubmittedAt ?? a.DueDate,
                Feedback = latestSub?.Feedback,
                GradedByName = latestSub?.GradedBy?.FullName ?? latestSub?.GradedBy?.UserName,
                DetailUrl = $"/Student/Course/{a.CourseItem.Chapter.CourseId}/Assignment/{a.CourseItemId}"
            });
        }

        // Load quizzes for target courses (only published quizzes, or quizzes with existing student submissions)
        var quizzes = await _context.Quizzes
            .AsNoTracking()
            .Where(q => targetCourseIds.Contains(q.CourseItem.Chapter.CourseId) &&
                        (q.IsPublished || q.Submissions.Any(s => s.StudentId == studentId)))
            .Include(q => q.CourseItem)
                .ThenInclude(ci => ci.Chapter)
                    .ThenInclude(ch => ch.Course)
            .Include(q => q.Submissions.Where(s => s.StudentId == studentId))
            .ToListAsync();

        foreach (var q in quizzes)
        {
            var bestSub = q.Submissions.OrderByDescending(s => s.Score).FirstOrDefault();
            bool isCompleted = bestSub != null;
            double? score = bestSub?.Score;
            double maxScore = 100.0;
            bool isPassed = bestSub != null && (bestSub.Score >= 50.0);

            string statusDisplay = "Not Attempted";
            if (bestSub != null)
            {
                if (bestSub.RequiresManualGrading && !bestSub.IsManualGradingCompleted)
                {
                    statusDisplay = "Pending Review";
                    isPassed = false;
                }
                else
                {
                    statusDisplay = isPassed ? "Passed" : "Failed";
                }
            }

            viewModel.GradeItems.Add(new StudentGradeItemViewModel
            {
                CourseId = q.CourseItem.Chapter.CourseId,
                CourseCode = q.CourseItem.Chapter.Course.Code,
                CourseTitle = q.CourseItem.Chapter.Course.Title,
                AssessmentId = q.Id,
                CourseItemId = q.CourseItemId,
                AssessmentTitle = q.CourseItem.Title,
                AssessmentType = "Quiz",
                Score = score,
                MaxScore = maxScore,
                IsPassed = isPassed,
                IsCompleted = isCompleted,
                StatusDisplay = statusDisplay,
                Date = bestSub?.SubmittedAt ?? DateTime.UtcNow,
                Feedback = (bestSub != null && bestSub.RequiresManualGrading && !bestSub.IsManualGradingCompleted)
                    ? "Submitted — essay responses awaiting instructor grading"
                    : (isPassed ? $"Passed with score {score}%" : (score.HasValue ? $"Score: {score}% (Passing: 50%)" : null)),
                DetailUrl = $"/Student/Course/{q.CourseItem.Chapter.CourseId}/Quiz/{q.CourseItemId}"
            });
        }

        viewModel.GradeItems = viewModel.GradeItems.OrderByDescending(g => g.Date).ToList();

        return viewModel;
    }

}
