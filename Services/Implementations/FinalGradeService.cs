using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;

namespace AUBDigitalAcademy.Services.Implementations;

public class FinalGradeService : IFinalGradeService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<FinalGradeService> _logger;

    public FinalGradeService(
        ApplicationDbContext context,
        ILogger<FinalGradeService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<CourseFinalGradesViewModel?> GetCourseFinalGradesAsync(
        int? courseId,
        string actorUserId,
        bool isAdmin)
    {
        if (string.IsNullOrWhiteSpace(actorUserId))
        {
            return null;
        }

        var availableCoursesQuery = _context.Courses
            .AsNoTracking()
            .Include(c => c.Semester)
            .Include(c => c.Major)
            .Include(c => c.Teacher)
            .AsQueryable();

        if (!isAdmin)
        {
            var assistedIds = await _context.CourseAssistants
                .AsNoTracking()
                .Where(ca => ca.AssistantId == actorUserId)
                .Select(ca => ca.CourseId)
                .ToListAsync();

            availableCoursesQuery = availableCoursesQuery
                .Where(c => c.TeacherId == actorUserId || assistedIds.Contains(c.Id));
        }

        var availableCourses = await availableCoursesQuery
            .OrderBy(c => c.Code)
            .ToListAsync();

        if (!availableCourses.Any())
        {
            if (courseId.HasValue && courseId.Value > 0)
            {
                return null;
            }

            return new CourseFinalGradesViewModel
            {
                IsAdmin = isAdmin,
                CanGrade = isAdmin
            };
        }

        Course? targetCourse;
        if (courseId.HasValue && courseId.Value > 0)
        {
            targetCourse = availableCourses.FirstOrDefault(c => c.Id == courseId.Value);
            if (targetCourse == null)
            {
                // Course either does not exist or caller is unauthorized
                return null;
            }
        }
        else
        {
            targetCourse = availableCourses.First();
        }

        bool canGrade = isAdmin || targetCourse.TeacherId == actorUserId;
        if (!canGrade)
        {
            canGrade = await _context.CourseAssistants
                .AsNoTracking()
                .AnyAsync(ca => ca.CourseId == targetCourse.Id && ca.AssistantId == actorUserId && ca.CanGrade);
        }

        var enrollments = await _context.Enrollments
            .AsNoTracking()
            .Where(e => e.CourseId == targetCourse.Id)
            .Include(e => e.Student)
            .OrderBy(e => e.Student.FullName ?? e.Student.UserName)
            .ToListAsync();

        var existingFinalGrades = await _context.FinalGrades
            .AsNoTracking()
            .Where(fg => fg.CourseId == targetCourse.Id)
            .Include(fg => fg.GradedBy)
            .ToDictionaryAsync(fg => fg.StudentId);

        var assessmentSnapshots = await ComputeCourseAssessmentSnapshotsAsync(targetCourse.Id);

        var totalVideoLessons = await _context.CourseItems
            .AsNoTracking()
            .CountAsync(ci => ci.Chapter.CourseId == targetCourse.Id &&
                              ci.Type == ItemType.Lesson &&
                              ci.Lesson != null &&
                              !string.IsNullOrEmpty(ci.Lesson.VideoUrl));

        var completedVideoCounts = totalVideoLessons > 0
            ? await _context.VideoLessonProgresses
                .AsNoTracking()
                .Where(v => v.IsCompleted &&
                            v.CourseItem.Chapter.CourseId == targetCourse.Id &&
                            v.CourseItem.Type == ItemType.Lesson &&
                            v.CourseItem.Lesson != null &&
                            !string.IsNullOrEmpty(v.CourseItem.Lesson.VideoUrl))
                .GroupBy(v => v.StudentId)
                .Select(g => new { StudentId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.StudentId, x => x.Count)
            : new Dictionary<string, int>();

        var rows = new List<CourseFinalGradeRowViewModel>(enrollments.Count);
        foreach (var enrollment in enrollments)
        {
            existingFinalGrades.TryGetValue(enrollment.StudentId, out var finalGrade);
            assessmentSnapshots.TryGetValue(enrollment.StudentId, out var snap);
            completedVideoCounts.TryGetValue(enrollment.StudentId, out int completedVideos);

            int videoPct = totalVideoLessons > 0
                ? Math.Min((int)Math.Round((double)completedVideos * 100.0 / totalVideoLessons), 100)
                : 0;

            rows.Add(new CourseFinalGradeRowViewModel
            {
                FinalGradeId = finalGrade?.Id,
                StudentId = enrollment.StudentId,
                StudentName = enrollment.Student.FullName ?? enrollment.Student.UserName ?? "Student",
                StudentEmail = enrollment.Student.Email ?? string.Empty,
                UniversityId = enrollment.Student.UniversityId,
                CompletedAssessmentsCount = snap?.CompletedCount ?? 0,
                TotalAssessmentsCount = snap?.TotalCount ?? 0,
                SuggestedAveragePercentage = snap?.AveragePercentage,
                VideoProgressPercentage = videoPct,
                Score = finalGrade?.Score,
                MaxScore = finalGrade?.MaxScore ?? 100.0,
                IsPublished = finalGrade?.IsPublished ?? false,
                Remarks = finalGrade?.Remarks,
                GradedByName = finalGrade?.GradedBy?.FullName ?? finalGrade?.GradedBy?.UserName,
                GradedAt = finalGrade?.GradedAt,
                PublishedAt = finalGrade?.PublishedAt
            });
        }

        return new CourseFinalGradesViewModel
        {
            CourseId = targetCourse.Id,
            CourseCode = targetCourse.Code,
            CourseTitle = targetCourse.Title,
            SemesterName = targetCourse.Semester?.Name ?? "N/A",
            MajorName = targetCourse.Major?.Name ?? "N/A",
            TeacherName = targetCourse.Teacher?.FullName ?? targetCourse.Teacher?.UserName ?? "Instructor",
            CanGrade = canGrade,
            IsAdmin = isAdmin,
            AvailableCourses = availableCourses.Select(c => new SelectListItem
            {
                Value = c.Id.ToString(),
                Text = $"{c.Code} — {c.Title}",
                Selected = c.Id == targetCourse.Id
            }).ToList(),
            Students = rows
        };
    }

    public async Task<FinalGradeOperationResult> SaveFinalGradeAsync(
        SaveFinalGradeInputModel model,
        string actorUserId,
        bool isAdmin)
    {
        if (model.CourseId <= 0 || string.IsNullOrWhiteSpace(model.StudentId) || string.IsNullOrWhiteSpace(actorUserId))
        {
            return new FinalGradeOperationResult(false, "Invalid course or student identifier.");
        }

        if (model.MaxScore <= 0)
        {
            return new FinalGradeOperationResult(false, "Maximum score must be greater than zero.");
        }

        if (model.Score < 0 || model.Score > model.MaxScore)
        {
            return new FinalGradeOperationResult(false, $"Score must be between 0 and {model.MaxScore}.");
        }

        var course = await _context.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == model.CourseId);
        if (course == null)
        {
            return new FinalGradeOperationResult(false, "Course not found.");
        }

        if (!await CanGradeCourseInternalAsync(course, actorUserId, isAdmin))
        {
            return new FinalGradeOperationResult(false, "You do not have permission to assign final grades for this course.");
        }

        bool isEnrolled = await _context.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.CourseId == model.CourseId && e.StudentId == model.StudentId);
        if (!isEnrolled)
        {
            return new FinalGradeOperationResult(false, "Student is not enrolled in this course.");
        }

        var now = DateTime.UtcNow;
        var cleanRemarks = string.IsNullOrWhiteSpace(model.Remarks) ? null : model.Remarks.Trim();

        var existing = await _context.FinalGrades
            .FirstOrDefaultAsync(fg => fg.CourseId == model.CourseId && fg.StudentId == model.StudentId);

        bool newlyPublished = false;
        if (existing == null)
        {
            existing = new FinalGrade
            {
                CourseId = model.CourseId,
                StudentId = model.StudentId,
                Score = Math.Round(model.Score, 2),
                MaxScore = Math.Round(model.MaxScore, 2),
                IsPublished = model.IsPublished,
                Remarks = cleanRemarks,
                GradedById = actorUserId,
                GradedAt = now,
                PublishedAt = model.IsPublished ? now : null,
                UpdatedAt = now
            };
            _context.FinalGrades.Add(existing);
            newlyPublished = model.IsPublished;
        }
        else
        {
            bool wasPublished = existing.IsPublished;
            existing.Score = Math.Round(model.Score, 2);
            existing.MaxScore = Math.Round(model.MaxScore, 2);
            existing.IsPublished = model.IsPublished;
            existing.Remarks = cleanRemarks;
            existing.GradedById = actorUserId;
            existing.GradedAt = now;
            existing.UpdatedAt = now;

            if (model.IsPublished && !wasPublished)
            {
                existing.PublishedAt = now;
                newlyPublished = true;
            }
            else if (!model.IsPublished)
            {
                existing.PublishedAt = null;
            }
        }

        if (newlyPublished)
        {
            _context.Notifications.Add(CreateFinalGradeNotification(
                model.StudentId,
                course.Code,
                course.Title,
                existing.Percentage,
                existing.IsPassed,
                now));
        }

        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "FinalGrade saved for CourseId={CourseId}, StudentId={StudentId}, Published={Published} by Actor={ActorId}",
            model.CourseId,
            model.StudentId,
            model.IsPublished,
            actorUserId);

        return new FinalGradeOperationResult(
            true,
            model.IsPublished
                ? "Final grade saved and released to the student transcript."
                : "Final grade saved as draft.");
    }

    public async Task<FinalGradeOperationResult> AutoCalculateDraftGradesAsync(
        int courseId,
        string actorUserId,
        bool isAdmin)
    {
        if (courseId <= 0 || string.IsNullOrWhiteSpace(actorUserId))
        {
            return new FinalGradeOperationResult(false, "Invalid course identifier.");
        }

        var course = await _context.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == courseId);
        if (course == null)
        {
            return new FinalGradeOperationResult(false, "Course not found.");
        }

        if (!await CanGradeCourseInternalAsync(course, actorUserId, isAdmin))
        {
            return new FinalGradeOperationResult(false, "You do not have permission to calculate final grades for this course.");
        }

        var enrolledStudentIds = await _context.Enrollments
            .AsNoTracking()
            .Where(e => e.CourseId == courseId)
            .Select(e => e.StudentId)
            .ToListAsync();

        if (!enrolledStudentIds.Any())
        {
            return new FinalGradeOperationResult(false, "No enrolled students found in this course.");
        }

        var snapshots = await ComputeCourseAssessmentSnapshotsAsync(courseId);
        var existingByStudent = await _context.FinalGrades
            .Where(fg => fg.CourseId == courseId)
            .ToDictionaryAsync(fg => fg.StudentId);

        var now = DateTime.UtcNow;
        int updatedCount = 0;

        foreach (var studentId in enrolledStudentIds)
        {
            if (!snapshots.TryGetValue(studentId, out var snap) || !snap.AveragePercentage.HasValue)
            {
                continue;
            }

            if (existingByStudent.TryGetValue(studentId, out var existing))
            {
                if (existing.IsPublished)
                {
                    // Never overwrite already-released official transcript grades during bulk draft calculation
                    continue;
                }

                existing.Score = snap.AveragePercentage.Value;
                existing.MaxScore = 100.0;
                existing.GradedById = actorUserId;
                existing.GradedAt = now;
                existing.UpdatedAt = now;
                updatedCount++;
            }
            else
            {
                _context.FinalGrades.Add(new FinalGrade
                {
                    CourseId = courseId,
                    StudentId = studentId,
                    Score = snap.AveragePercentage.Value,
                    MaxScore = 100.0,
                    IsPublished = false,
                    Remarks = "Calculated from unweighted assessment average",
                    GradedById = actorUserId,
                    GradedAt = now,
                    UpdatedAt = now
                });
                updatedCount++;
            }
        }

        await _context.SaveChangesAsync();

        return updatedCount > 0
            ? new FinalGradeOperationResult(true, $"Calculated draft final grades for {updatedCount} student(s) (unpublished).")
            : new FinalGradeOperationResult(true, "No unpublished assessment averages needed updating.");
    }

    public async Task<FinalGradeOperationResult> PublishCourseFinalGradesAsync(
        int courseId,
        bool publish,
        string actorUserId,
        bool isAdmin)
    {
        if (courseId <= 0 || string.IsNullOrWhiteSpace(actorUserId))
        {
            return new FinalGradeOperationResult(false, "Invalid course identifier.");
        }

        var course = await _context.Courses
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == courseId);
        if (course == null)
        {
            return new FinalGradeOperationResult(false, "Course not found.");
        }

        if (!await CanGradeCourseInternalAsync(course, actorUserId, isAdmin))
        {
            return new FinalGradeOperationResult(false, "You do not have permission to publish final grades for this course.");
        }

        var grades = await _context.FinalGrades
            .Where(fg => fg.CourseId == courseId)
            .ToListAsync();

        if (!grades.Any())
        {
            return new FinalGradeOperationResult(false, "No saved final grades exist for this course yet.");
        }

        var now = DateTime.UtcNow;
        int changedCount = 0;

        foreach (var grade in grades)
        {
            if (grade.IsPublished == publish)
            {
                continue;
            }

            grade.IsPublished = publish;
            grade.UpdatedAt = now;
            if (publish)
            {
                grade.PublishedAt = now;
                _context.Notifications.Add(CreateFinalGradeNotification(
                    grade.StudentId,
                    course.Code,
                    course.Title,
                    grade.Percentage,
                    grade.IsPassed,
                    now));
            }
            else
            {
                grade.PublishedAt = null;
            }

            changedCount++;
        }

        await _context.SaveChangesAsync();

        if (changedCount == 0)
        {
            return new FinalGradeOperationResult(true, publish ? "All saved final grades are already published." : "All saved final grades are already unpublished.");
        }

        return new FinalGradeOperationResult(
            true,
            publish
                ? $"Published {changedCount} final grade(s) to student transcripts."
                : $"Unpublished {changedCount} final grade(s).");
    }

    public async Task<AdminFinalGradesViewModel> GetAdminFinalGradesPagedAsync(
        int? semesterId = null,
        int? majorId = null,
        int? courseId = null,
        string? search = null,
        bool? isPublished = null,
        int page = 1,
        int pageSize = 20)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);

        var semesters = await _context.Semesters
            .AsNoTracking()
            .OrderByDescending(s => s.StartDate)
            .ToListAsync();

        var majors = await _context.Majors
            .AsNoTracking()
            .OrderBy(m => m.Name)
            .ToListAsync();

        var courses = await _context.Courses
            .AsNoTracking()
            .OrderBy(c => c.Code)
            .ToListAsync();

        var baseQuery = BuildAdminFilterQuery(semesterId, majorId, courseId, search, isPublished);

        var allFilteredStats = await baseQuery
            .Select(fg => new
            {
                fg.IsPublished,
                fg.Score,
                fg.MaxScore
            })
            .ToListAsync();

        int totalCount = allFilteredStats.Count;
        int publishedCount = allFilteredStats.Count(x => x.IsPublished);
        int passedCount = allFilteredStats.Count(x => x.MaxScore > 0 && (x.Score / x.MaxScore) * 100.0 >= 50.0);
        double avgPct = allFilteredStats.Any(x => x.MaxScore > 0)
            ? Math.Round(allFilteredStats.Where(x => x.MaxScore > 0).Average(x => (x.Score / x.MaxScore) * 100.0), 2)
            : 0.0;

        int totalPages = Math.Max(1, (int)Math.Ceiling((double)totalCount / pageSize));
        int currentPage = Math.Clamp(page, 1, totalPages);

        var rows = await baseQuery
            .OrderByDescending(fg => fg.UpdatedAt)
            .ThenBy(fg => fg.Course.Code)
            .ThenBy(fg => fg.Student.FullName ?? fg.Student.UserName)
            .Skip((currentPage - 1) * pageSize)
            .Take(pageSize)
            .Select(fg => new AdminFinalGradeRowViewModel
            {
                FinalGradeId = fg.Id,
                StudentId = fg.StudentId,
                StudentName = fg.Student.FullName ?? fg.Student.UserName ?? "Student",
                UniversityId = fg.Student.UniversityId,
                StudentEmail = fg.Student.Email ?? string.Empty,
                CourseId = fg.CourseId,
                CourseCode = fg.Course.Code,
                CourseTitle = fg.Course.Title,
                SemesterName = fg.Course.Semester.Name,
                MajorName = fg.Course.Major.Name,
                Score = fg.Score,
                MaxScore = fg.MaxScore,
                Percentage = fg.MaxScore > 0 ? Math.Round((fg.Score / fg.MaxScore) * 100.0, 2) : 0.0,
                IsPassed = fg.MaxScore > 0 && (fg.Score / fg.MaxScore) * 100.0 >= 50.0,
                IsPublished = fg.IsPublished,
                Remarks = fg.Remarks,
                GradedByName = fg.GradedBy != null ? (fg.GradedBy.FullName ?? fg.GradedBy.UserName) : null,
                GradedAt = fg.GradedAt,
                PublishedAt = fg.PublishedAt
            })
            .ToListAsync();

        return new AdminFinalGradesViewModel
        {
            SelectedSemesterId = semesterId,
            SelectedMajorId = majorId,
            SelectedCourseId = courseId,
            Search = search,
            SelectedPublished = isPublished,
            SemesterOptions = semesters.Select(s => new SelectListItem
            {
                Value = s.Id.ToString(),
                Text = s.Name,
                Selected = semesterId == s.Id
            }).ToList(),
            MajorOptions = majors.Select(m => new SelectListItem
            {
                Value = m.Id.ToString(),
                Text = m.Name,
                Selected = majorId == m.Id
            }).ToList(),
            CourseOptions = courses.Select(c => new SelectListItem
            {
                Value = c.Id.ToString(),
                Text = $"{c.Code} — {c.Title}",
                Selected = courseId == c.Id
            }).ToList(),
            TotalRecords = totalCount,
            PublishedRecords = publishedCount,
            PassedRecords = passedCount,
            AveragePercentage = avgPct,
            Records = rows,
            Pagination = new PaginationViewModel
            {
                Page = currentPage,
                PageSize = pageSize,
                TotalCount = totalCount,
                Action = "FinalGrades",
                Controller = "Admin",
                ItemLabel = "final grade records",
                RouteValues = new Dictionary<string, string?>
                {
                    ["semesterId"] = semesterId?.ToString(),
                    ["majorId"] = majorId?.ToString(),
                    ["courseId"] = courseId?.ToString(),
                    ["search"] = search,
                    ["isPublished"] = isPublished?.ToString()
                }
            }
        };
    }

    public async Task<List<AdminFinalGradeRowViewModel>> GetAdminFinalGradesForExportAsync(
        int? semesterId = null,
        int? majorId = null,
        int? courseId = null,
        string? search = null,
        bool? isPublished = null)
    {
        return await BuildAdminFilterQuery(semesterId, majorId, courseId, search, isPublished)
            .OrderBy(fg => fg.Course.Code)
            .ThenBy(fg => fg.Student.FullName ?? fg.Student.UserName)
            .Select(fg => new AdminFinalGradeRowViewModel
            {
                FinalGradeId = fg.Id,
                StudentId = fg.StudentId,
                StudentName = fg.Student.FullName ?? fg.Student.UserName ?? "Student",
                UniversityId = fg.Student.UniversityId,
                StudentEmail = fg.Student.Email ?? string.Empty,
                CourseId = fg.CourseId,
                CourseCode = fg.Course.Code,
                CourseTitle = fg.Course.Title,
                SemesterName = fg.Course.Semester.Name,
                MajorName = fg.Course.Major.Name,
                Score = fg.Score,
                MaxScore = fg.MaxScore,
                Percentage = fg.MaxScore > 0 ? Math.Round((fg.Score / fg.MaxScore) * 100.0, 2) : 0.0,
                IsPassed = fg.MaxScore > 0 && (fg.Score / fg.MaxScore) * 100.0 >= 50.0,
                IsPublished = fg.IsPublished,
                Remarks = fg.Remarks,
                GradedByName = fg.GradedBy != null ? (fg.GradedBy.FullName ?? fg.GradedBy.UserName) : null,
                GradedAt = fg.GradedAt,
                PublishedAt = fg.PublishedAt
            })
            .ToListAsync();
    }

    public async Task<StudentTranscriptViewModel> GetStudentTranscriptAsync(string studentId)
    {
        var student = await _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == studentId);

        int enrolledCoursesCount = await _context.Enrollments
            .AsNoTracking()
            .CountAsync(e => e.StudentId == studentId);

        var primaryMajor = await _context.Enrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId)
            .OrderByDescending(e => e.EnrolledAt)
            .Select(e => e.Course.Major.Name)
            .FirstOrDefaultAsync();

        var publishedRecords = await _context.FinalGrades
            .AsNoTracking()
            .Where(fg => fg.StudentId == studentId && fg.IsPublished)
            .OrderByDescending(fg => fg.Course.Semester.StartDate)
            .ThenBy(fg => fg.Course.Code)
            .Select(fg => new StudentTranscriptRowViewModel
            {
                FinalGradeId = fg.Id,
                CourseId = fg.CourseId,
                CourseCode = fg.Course.Code,
                CourseTitle = fg.Course.Title,
                SemesterName = fg.Course.Semester.Name,
                MajorName = fg.Course.Major.Name,
                InstructorName = fg.Course.Teacher.FullName ?? fg.Course.Teacher.UserName ?? "Instructor",
                Score = fg.Score,
                MaxScore = fg.MaxScore,
                Percentage = fg.MaxScore > 0 ? Math.Round((fg.Score / fg.MaxScore) * 100.0, 2) : 0.0,
                IsPassed = fg.MaxScore > 0 && (fg.Score / fg.MaxScore) * 100.0 >= 50.0,
                Remarks = fg.Remarks,
                GradedByName = fg.GradedBy != null ? (fg.GradedBy.FullName ?? fg.GradedBy.UserName) : null,
                PublishedAt = fg.PublishedAt,
                GradedAt = fg.GradedAt
            })
            .ToListAsync();

        var publishedCourseIds = publishedRecords.Select(r => r.CourseId).ToHashSet();
        int pendingCount = Math.Max(0, enrolledCoursesCount - publishedCourseIds.Count);

        return new StudentTranscriptViewModel
        {
            StudentId = studentId,
            StudentName = student?.FullName ?? student?.UserName ?? "Student",
            UniversityId = student?.UniversityId,
            StudentEmail = student?.Email ?? string.Empty,
            DateOfBirth = student?.DateOfBirth,
            YearOfStudy = student?.YearOfStudy,
            PrimaryMajor = primaryMajor ?? publishedRecords.Select(r => r.MajorName).FirstOrDefault(),
            GeneratedAtUtc = DateTime.UtcNow,
            EnrolledCoursesCount = enrolledCoursesCount,
            PendingReleaseCount = pendingCount,
            Records = publishedRecords
        };
    }

    private IQueryable<FinalGrade> BuildAdminFilterQuery(
        int? semesterId,
        int? majorId,
        int? courseId,
        string? search,
        bool? isPublished)
    {
        var query = _context.FinalGrades
            .AsNoTracking()
            .AsQueryable();

        if (semesterId.HasValue && semesterId.Value > 0)
        {
            query = query.Where(fg => fg.Course.SemesterId == semesterId.Value);
        }

        if (majorId.HasValue && majorId.Value > 0)
        {
            query = query.Where(fg => fg.Course.MajorId == majorId.Value);
        }

        if (courseId.HasValue && courseId.Value > 0)
        {
            query = query.Where(fg => fg.CourseId == courseId.Value);
        }

        if (isPublished.HasValue)
        {
            query = query.Where(fg => fg.IsPublished == isPublished.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(fg =>
                (fg.Student.FullName != null && fg.Student.FullName.Contains(term)) ||
                (fg.Student.UserName != null && fg.Student.UserName.Contains(term)) ||
                (fg.Student.UniversityId != null && fg.Student.UniversityId.Contains(term)) ||
                (fg.Student.Email != null && fg.Student.Email.Contains(term)) ||
                fg.Course.Code.Contains(term) ||
                fg.Course.Title.Contains(term));
        }

        return query;
    }

    private async Task<bool> CanGradeCourseInternalAsync(Course course, string actorUserId, bool isAdmin)
    {
        if (isAdmin || course.TeacherId == actorUserId)
        {
            return true;
        }

        return await _context.CourseAssistants
            .AsNoTracking()
            .AnyAsync(ca => ca.CourseId == course.Id && ca.AssistantId == actorUserId && ca.CanGrade);
    }

    private sealed record StudentAssessmentSnapshot(int CompletedCount, int TotalCount, double? AveragePercentage);

    private async Task<Dictionary<string, StudentAssessmentSnapshot>> ComputeCourseAssessmentSnapshotsAsync(int courseId)
    {
        var assignments = await _context.Assignments
            .AsNoTracking()
            .Where(a => a.CourseItem.Chapter.CourseId == courseId)
            .Select(a => new
            {
                a.Id,
                MaxScore = a.MaxScore > 0 ? a.MaxScore : 100.0
            })
            .ToListAsync();

        var quizzes = await _context.Quizzes
            .AsNoTracking()
            .Where(q => q.CourseItem.Chapter.CourseId == courseId && q.IsPublished)
            .Select(q => q.Id)
            .ToListAsync();

        int totalAssessments = assignments.Count + quizzes.Count;

        var assignmentMaxById = assignments.ToDictionary(a => a.Id, a => a.MaxScore);
        var assignmentIds = assignmentMaxById.Keys.ToList();

        var studentPercentages = new Dictionary<string, List<double>>();

        if (assignmentIds.Any())
        {
            var latestGradedAssignments = await _context.AssignmentSubmissions
                .AsNoTracking()
                .Where(s => assignmentIds.Contains(s.AssignmentId) &&
                            s.IsLatest &&
                            s.Status == SubmissionStatus.Graded &&
                            s.Score.HasValue)
                .Select(s => new { s.StudentId, s.AssignmentId, Score = s.Score!.Value })
                .ToListAsync();

            foreach (var item in latestGradedAssignments)
            {
                double max = assignmentMaxById.TryGetValue(item.AssignmentId, out var m) && m > 0 ? m : 100.0;
                double pct = Math.Clamp((item.Score / max) * 100.0, 0.0, 100.0);
                if (!studentPercentages.TryGetValue(item.StudentId, out var list))
                {
                    list = new List<double>();
                    studentPercentages[item.StudentId] = list;
                }
                list.Add(pct);
            }
        }

        if (quizzes.Any())
        {
            var bestQuizScores = await _context.QuizSubmissions
                .AsNoTracking()
                .Where(s => quizzes.Contains(s.QuizId) &&
                            (!s.RequiresManualGrading || s.IsManualGradingCompleted))
                .GroupBy(s => new { s.StudentId, s.QuizId })
                .Select(g => new { g.Key.StudentId, g.Key.QuizId, BestScore = g.Max(x => x.Score) })
                .ToListAsync();

            foreach (var item in bestQuizScores)
            {
                double pct = Math.Clamp(item.BestScore, 0.0, 100.0);
                if (!studentPercentages.TryGetValue(item.StudentId, out var list))
                {
                    list = new List<double>();
                    studentPercentages[item.StudentId] = list;
                }
                list.Add(pct);
            }
        }

        var result = new Dictionary<string, StudentAssessmentSnapshot>();
        foreach (var (studentId, scores) in studentPercentages)
        {
            double? avg = scores.Any() ? Math.Round(scores.Average(), 2) : null;
            result[studentId] = new StudentAssessmentSnapshot(scores.Count, totalAssessments, avg);
        }

        return result;
    }

    private static Notification CreateFinalGradeNotification(
        string studentId,
        string courseCode,
        string courseTitle,
        double percentage,
        bool isPassed,
        DateTime now)
    {
        return new Notification
        {
            UserId = studentId,
            Type = NotificationType.GradeReleased,
            Title = $"Final Grade Released: {courseCode}",
            Message = $"Your final grade for {courseCode} ({courseTitle}) has been released: {percentage}% ({(isPassed ? "Passed" : "Failed")}).",
            TargetUrl = "/Student/Transcript",
            IsRead = false,
            CreatedAt = now
        };
    }
}
