using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AUBDigitalAcademy.Services.Implementations;

public class AdminService : IAdminService
{
    private readonly ApplicationDbContext _context;

    public AdminService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<AdminDashboardViewModel> GetDashboardAsync(string? currentUserId, string fallbackAdminName)
    {
        var model = new AdminDashboardViewModel
        {
            CurrentDateFormatted = DateTime.Now.ToString("MMMM d, yyyy"),
            AdminFullName = fallbackAdminName
        };

        if (!string.IsNullOrWhiteSpace(currentUserId))
        {
            var fullName = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == currentUserId)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(fullName))
            {
                model.AdminFullName = fullName;
            }
        }

        // Role counts computed server-side without loading User entities
        var roleCounts = await (
            from ur in _context.UserRoles.AsNoTracking()
            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where r.Name == "Student" || r.Name == "Teacher"
            group ur by r.Name into g
            select new { RoleName = g.Key, Count = g.Count() }
        ).ToListAsync();

        model.TotalStudents = roleCounts.FirstOrDefault(r => r.RoleName == "Student")?.Count ?? 0;
        model.TotalTeachers = roleCounts.FirstOrDefault(r => r.RoleName == "Teacher")?.Count ?? 0;

        // 1. Core KPIs
        model.TotalCourses = await _context.Courses.CountAsync();
        model.PublishedCourses = await _context.Courses.CountAsync(c => c.Status == CourseStatus.Published);
        model.DraftCourses = model.TotalCourses - model.PublishedCourses;
        model.TotalModules = await _context.Chapters.CountAsync();
        model.TotalEnrollments = await _context.Enrollments.CountAsync();
        model.TotalQuizzes = await _context.Quizzes.CountAsync();

        // 2. Term Metadata
        var currentSemName = await _context.Semesters
            .AsNoTracking()
            .Where(s => s.IsCurrent)
            .Select(s => s.Name)
            .FirstOrDefaultAsync();
        if (!string.IsNullOrWhiteSpace(currentSemName))
        {
            model.CurrentSemesterName = currentSemName;
        }

        // 3. Majors Distribution (SQL-side counts via projection)
        var majorStats = await _context.Majors
            .AsNoTracking()
            .Select(m => new
            {
                m.Name,
                m.Code,
                CourseCount = m.Courses.Count(),
                StudentCount = m.Courses.Sum(c => c.Enrollments.Count())
            })
            .ToListAsync();

        var colorPalette = new[] { "#2563EB", "#0891B2", "#D97706", "#16A34A", "#7C3AED", "#4F46E5" };
        int totalMajorStudents = majorStats.Sum(m => m.StudentCount);
        int colorIdx = 0;

        foreach (var m in majorStats)
        {
            double pct = totalMajorStudents > 0 ? Math.Round((double)m.StudentCount / totalMajorStudents * 100, 1) : 0;
            model.MajorsDistribution.Add(new MajorEnrollmentStatViewModel
            {
                MajorName = m.Name,
                MajorCode = m.Code,
                StudentCount = m.StudentCount,
                CourseCount = m.CourseCount,
                Percentage = pct,
                ColorHex = colorPalette[colorIdx % colorPalette.Length]
            });
            colorIdx++;
        }

        // 4. Semesters Distribution (SQL-side counts via projection)
        model.SemesterDistribution = await _context.Semesters
            .AsNoTracking()
            .OrderBy(s => s.StartDate)
            .Take(6)
            .Select(s => new SemesterCourseStatViewModel
            {
                SemesterName = s.Name,
                SemesterCode = s.Code,
                CourseCount = s.Courses.Count(),
                EnrollmentCount = s.Courses.Sum(c => c.Enrollments.Count()),
                IsCurrent = s.IsCurrent
            })
            .ToListAsync();

        // 5. Recent Student Enrollments (up to 5, SQL-side counts via projection)
        var recentEnrollments = await _context.Enrollments
            .AsNoTracking()
            .OrderByDescending(e => e.EnrolledAt)
            .Take(5)
            .Select(e => new
            {
                e.Id,
                e.StudentId,
                StudentName = e.Student.FullName ?? "Student",
                UniversityId = e.Student.UniversityId ?? "N/A",
                AvatarUrl = e.Student.Avatar,
                e.CourseId,
                CourseCode = e.Course.Code ?? "AUB",
                CourseTitle = e.Course.Title ?? "Course",
                e.EnrolledAt,
                TotalItems = e.Course.Chapters
                    .SelectMany(ch => ch.CourseItems)
                    .Count(ci => ci.Type == ItemType.Lesson),
                CompletedItems = _context.CourseProgresses
                    .Count(cp => cp.StudentId == e.StudentId
                              && cp.IsCompleted
                              && cp.CourseItem.Type == ItemType.Lesson
                              && cp.CourseItem.Chapter.CourseId == e.CourseId)
            })
            .ToListAsync();

        foreach (var e in recentEnrollments)
        {
            int progPct = e.TotalItems > 0 ? (int)Math.Round((double)e.CompletedItems / e.TotalItems * 100) : 0;
            int clampedPct = Math.Min(100, Math.Max(0, progPct));

            model.RecentEnrollments.Add(new DashboardRecentEnrollmentViewModel
            {
                EnrollmentId = e.Id,
                StudentId = e.StudentId,
                StudentName = e.StudentName,
                UniversityId = e.UniversityId,
                AvatarUrl = e.AvatarUrl,
                CourseId = e.CourseId,
                CourseCode = e.CourseCode,
                CourseTitle = e.CourseTitle,
                EnrolledAt = e.EnrolledAt,
                ProgressPercentage = clampedPct,
                Status = clampedPct >= 100 ? "Completed" : "Active"
            });
        }

        // 6. Upcoming / Published Quizzes (up to 4, SQL-side QuestionCount)
        model.RecentQuizzes = await _context.Quizzes
            .AsNoTracking()
            .Where(q => q.IsPublished)
            .OrderByDescending(q => q.Id)
            .Take(4)
            .Select(q => new DashboardQuizItemViewModel
            {
                QuizId = q.Id,
                Title = q.CourseItem.Title ?? "Course Quiz",
                CourseTitle = q.CourseItem.Chapter.Course.Title ?? "Academic Course",
                CourseCode = q.CourseItem.Chapter.Course.Code ?? "AUB",
                TimeLimitMinutes = q.TimeLimitMinutes,
                PassingScore = q.PassingScore,
                QuestionCount = q.Questions.Count(),
                IsPublished = q.IsPublished
            })
            .ToListAsync();

        // 7. Real Recent Institutional Activity Log (projected)
        var recentActivities = new List<DashboardActivityItemViewModel>();

        foreach (var e in recentEnrollments.Take(3))
        {
            recentActivities.Add(new DashboardActivityItemViewModel
            {
                Title = $"Student Enrolled: {e.StudentName}",
                Description = $"Enrolled in {e.CourseCode} - {e.CourseTitle}",
                Timestamp = e.EnrolledAt,
                IconClass = "bi-person-check-fill",
                IconColorClass = "icon-green"
            });
        }

        var recentSubmissions = await _context.QuizSubmissions
            .AsNoTracking()
            .OrderByDescending(qs => qs.SubmittedAt)
            .Take(3)
            .Select(qs => new
            {
                StudentName = qs.Student.FullName ?? "Student",
                QuizTitle = qs.Quiz.CourseItem.Title ?? "Evaluation",
                qs.Score,
                qs.IsPassed,
                qs.SubmittedAt
            })
            .ToListAsync();

        foreach (var qs in recentSubmissions)
        {
            recentActivities.Add(new DashboardActivityItemViewModel
            {
                Title = $"Quiz Completed: {qs.StudentName}",
                Description = $"Score: {qs.Score:F1}% on {qs.QuizTitle} ({(qs.IsPassed ? "Passed" : "Did not pass")})",
                Timestamp = qs.SubmittedAt,
                IconClass = "bi-clipboard-check-fill",
                IconColorClass = "icon-purple"
            });
        }

        var recentCreatedCourses = await _context.Courses
            .AsNoTracking()
            .OrderByDescending(c => c.CreatedAt)
            .Take(2)
            .Select(c => new
            {
                c.Code,
                c.Title,
                TeacherName = c.Teacher != null ? c.Teacher.FullName : "Faculty",
                c.CreatedAt
            })
            .ToListAsync();

        foreach (var c in recentCreatedCourses)
        {
            recentActivities.Add(new DashboardActivityItemViewModel
            {
                Title = $"Course Created: {c.Code}",
                Description = $"{c.Title} (Instructor: {c.TeacherName ?? "Faculty"})",
                Timestamp = c.CreatedAt,
                IconClass = "bi-journal-bookmark-fill",
                IconColorClass = "icon-cyan"
            });
        }

        model.RecentActivities = recentActivities
            .OrderByDescending(a => a.Timestamp)
            .Take(6)
            .Select(a =>
            {
                var span = DateTime.UtcNow - a.Timestamp;
                if (span.TotalMinutes < 60)
                    a.TimeAgo = $"{(int)Math.Max(1, span.TotalMinutes)}m ago";
                else if (span.TotalHours < 24)
                    a.TimeAgo = $"{(int)span.TotalHours}h ago";
                else
                    a.TimeAgo = $"{(int)span.TotalDays}d ago";
                return a;
            })
            .ToList();

        return model;
    }

    public async Task<AdminFileManagementViewModel> GetFilesPagedAsync(int page = 1, int pageSize = 20)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);

        var stats = await _context.AssignmentAttachments
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalCount = g.Count(),
                ActiveCount = g.Count(a => !a.IsDeleted),
                DeletedCount = g.Count(a => a.IsDeleted),
                TotalBytes = g.Sum(a => a.FileSizeBytes)
            })
            .FirstOrDefaultAsync();

        int totalCount = stats?.TotalCount ?? 0;
        int totalPages = Math.Max(1, (int)Math.Ceiling((double)totalCount / pageSize));
        int currentPage = Math.Clamp(page, 1, totalPages);

        var items = await _context.AssignmentAttachments
            .AsNoTracking()
            .OrderByDescending(a => a.UploadedAt)
            .Skip((currentPage - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AdminFileItemViewModel
            {
                Id = a.Id,
                SubmissionId = a.SubmissionId,
                OriginalFileName = a.OriginalFileName,
                StoragePath = a.StoragePath,
                FileSizeBytes = a.FileSizeBytes,
                ContentType = a.ContentType,
                UploadedAt = a.UploadedAt,
                StudentId = a.Submission.StudentId,
                StudentName = a.Submission.Student.FullName ?? a.Submission.Student.UserName ?? "Student",
                StudentEmail = a.Submission.Student.Email ?? "",
                AssignmentId = a.Submission.AssignmentId,
                AssignmentTitle = a.Submission.Assignment.CourseItem.Title ?? "Assignment",
                CourseCode = a.Submission.Assignment.CourseItem.Chapter.Course.Code ?? "",
                CourseTitle = a.Submission.Assignment.CourseItem.Chapter.Course.Title ?? "",
                IsDeleted = a.IsDeleted,
                DeletedAt = a.DeletedAt,
                DeletedByName = a.DeletedBy != null ? (a.DeletedBy.FullName ?? a.DeletedBy.UserName) : null,
                DeletionReason = a.DeletionReason,
                RestoredAt = a.RestoredAt,
                RestoredByName = a.RestoredBy != null ? (a.RestoredBy.FullName ?? a.RestoredBy.UserName) : null
            })
            .ToListAsync();

        return new AdminFileManagementViewModel
        {
            Files = items,
            Page = currentPage,
            PageSize = pageSize,
            TotalFilesCount = totalCount,
            ActiveFilesCount = stats?.ActiveCount ?? 0,
            SoftDeletedFilesCount = stats?.DeletedCount ?? 0,
            TotalStorageBytes = stats?.TotalBytes ?? 0
        };
    }

    public async Task<(bool Success, string Message)> SoftDeleteFileAsync(int id, string? reason, string? currentUserId)
    {
        var attachment = await _context.AssignmentAttachments.FindAsync(id);
        if (attachment == null)
        {
            return (false, "File not found.");
        }

        attachment.IsDeleted = true;
        attachment.DeletedAt = DateTime.UtcNow;
        attachment.DeletedById = currentUserId;
        attachment.DeletionReason = !string.IsNullOrWhiteSpace(reason) ? reason.Trim() : "Administrative soft-delete";

        await _context.SaveChangesAsync();
        return (true, $"File '{attachment.OriginalFileName}' has been soft-deleted.");
    }

    public async Task<(bool Success, string Message)> RestoreFileAsync(int id, string? currentUserId)
    {
        var attachment = await _context.AssignmentAttachments.FindAsync(id);
        if (attachment == null)
        {
            return (false, "File not found.");
        }

        attachment.IsDeleted = false;
        attachment.RestoredAt = DateTime.UtcNow;
        attachment.RestoredById = currentUserId;

        await _context.SaveChangesAsync();
        return (true, $"File '{attachment.OriginalFileName}' has been restored.");
    }

    public async Task<(string StoragePath, string OriginalFileName)?> GetAttachmentLocationAsync(int id)
    {
        var attachment = await _context.AssignmentAttachments
            .AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new { a.StoragePath, a.OriginalFileName })
            .FirstOrDefaultAsync();

        return attachment == null ? null : (attachment.StoragePath, attachment.OriginalFileName);
    }

    public async Task<AdminLoginHistoryViewModel> GetLoginHistoryPagedAsync(
        string? search = null,
        bool? isSuccess = null,
        string? method = null,
        int page = 1,
        int pageSize = 20)
    {
        int normalizedPageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);
        int normalizedPage = Math.Max(1, page);
        var since24h = DateTime.UtcNow.AddHours(-24);

        var stats = await _context.LoginHistories
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Success = g.Count(x => x.IsSuccess),
                Failed = g.Count(x => !x.IsSuccess),
                Last24h = g.Count(x => x.AttemptedAtUtc >= since24h)
            })
            .FirstOrDefaultAsync();

        var availableMethods = await _context.LoginHistories
            .AsNoTracking()
            .Select(x => x.LoginMethod)
            .Distinct()
            .OrderBy(m => m)
            .ToListAsync();

        var query = _context.LoginHistories.AsNoTracking().AsQueryable();

        if (isSuccess.HasValue)
        {
            query = query.Where(x => x.IsSuccess == isSuccess.Value);
        }

        if (!string.IsNullOrWhiteSpace(method))
        {
            var trimmedMethod = method.Trim();
            query = query.Where(x => x.LoginMethod == trimmedMethod);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                x.AttemptedIdentifier.Contains(term) ||
                (x.IpAddress != null && x.IpAddress.Contains(term)) ||
                (x.Status != null && x.Status.Contains(term)) ||
                (x.User != null && (
                    x.User.FullName.Contains(term) ||
                    (x.User.Email != null && x.User.Email.Contains(term)) ||
                    (x.User.UniversityId != null && x.User.UniversityId.Contains(term)))));
        }

        int filteredCount = await query.CountAsync();
        int totalPages = normalizedPageSize > 0 ? Math.Max(1, (int)Math.Ceiling((double)filteredCount / normalizedPageSize)) : 1;
        if (normalizedPage > totalPages)
        {
            normalizedPage = totalPages;
        }

        var items = await query
            .OrderByDescending(x => x.AttemptedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(x => new AdminLoginHistoryItemViewModel
            {
                Id = x.Id,
                UserId = x.UserId,
                UserDisplayName = x.User != null ? x.User.FullName : "Unresolved Account",
                UserEmail = x.User != null ? x.User.Email : null,
                UserUniversityId = x.User != null ? x.User.UniversityId : null,
                AttemptedIdentifier = x.AttemptedIdentifier,
                LoginMethod = x.LoginMethod,
                IsSuccess = x.IsSuccess,
                Status = x.Status,
                FailureReason = x.FailureReason,
                IpAddress = x.IpAddress,
                UserAgent = x.UserAgent,
                AttemptedAtUtc = x.AttemptedAtUtc
            })
            .ToListAsync();

        return new AdminLoginHistoryViewModel
        {
            Items = items,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            FilteredTotalCount = filteredCount,
            TotalAttemptsCount = stats?.Total ?? 0,
            SuccessfulLoginsCount = stats?.Success ?? 0,
            FailedAttemptsCount = stats?.Failed ?? 0,
            Last24HoursCount = stats?.Last24h ?? 0,
            Search = search?.Trim(),
            IsSuccess = isSuccess,
            Method = method?.Trim(),
            AvailableMethods = availableMethods
        };
    }

    public async Task<AdminTeacherManagementViewModel> GetTeacherManagementAsync(
        string? role = null,
        string? search = null,
        bool? status = null,
        int page = 1,
        int pageSize = 20)
    {
        var normalizedPageSize = Math.Clamp(pageSize, 1, 100);
        var normalizedPage = Math.Max(1, page);
        var selectedRole = string.Equals(role, "Teacher", StringComparison.OrdinalIgnoreCase)
            ? "Teacher"
            : string.Equals(role, "Assistance", StringComparison.OrdinalIgnoreCase)
                ? "Assistance"
                : "All";

        // 1. Faculty role assignments (Teachers & Teaching Assistants)
        var facultyRoleRows = await (
            from ur in _context.UserRoles.AsNoTracking()
            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where r.Name == "Teacher" || r.Name == "Assistance"
            select new { ur.UserId, RoleName = r.Name! }
        ).ToListAsync();

        var roleByUserId = facultyRoleRows
            .GroupBy(x => x.UserId)
            .ToDictionary(
                g => g.Key,
                g => g.Any(x => x.RoleName == "Teacher") ? "Teacher" : "Assistance");

        var allFacultyIds = roleByUserId.Keys.ToList();
        var totalTeachers = roleByUserId.Values.Count(r => r == "Teacher");
        var totalAssistants = roleByUserId.Values.Count(r => r == "Assistance");

        var activeFaculty = allFacultyIds.Count == 0
            ? 0
            : await _context.Users.AsNoTracking()
                .CountAsync(u => allFacultyIds.Contains(u.Id) && u.IsActive);

        var totalTaughtAssignments = allFacultyIds.Count == 0
            ? 0
            : await _context.Courses.AsNoTracking()
                .CountAsync(c => allFacultyIds.Contains(c.TeacherId));

        var totalAssistedAssignments = allFacultyIds.Count == 0
            ? 0
            : await _context.CourseAssistants.AsNoTracking()
                .CountAsync(ca => allFacultyIds.Contains(ca.AssistantId));

        // 2. Apply selected filters
        var targetIds = selectedRole == "All"
            ? allFacultyIds
            : roleByUserId.Where(kv => kv.Value == selectedRole).Select(kv => kv.Key).ToList();

        var query = _context.Users
            .AsNoTracking()
            .Where(u => targetIds.Contains(u.Id));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(u =>
                (u.FullName != null && u.FullName.ToLower().Contains(term)) ||
                (u.Email != null && u.Email.ToLower().Contains(term)) ||
                (u.UniversityId != null && u.UniversityId.ToLower().Contains(term)));
        }

        if (status.HasValue)
        {
            query = query.Where(u => u.IsActive == status.Value);
        }

        var filteredCount = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling((double)filteredCount / normalizedPageSize));
        if (normalizedPage > totalPages)
        {
            normalizedPage = totalPages;
        }

        var pagedUsers = await query
            .OrderByDescending(u => u.TaughtCourses.Count + u.AssistedCourses.Count)
            .ThenBy(u => u.FullName)
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.UniversityId,
                u.IsActive,
                u.CreatedAt
            })
            .ToListAsync();

        var pagedUserIds = pagedUsers.Select(u => u.Id).ToList();

        var taughtCourses = pagedUserIds.Count == 0
            ? new List<TeacherCourseProjection>()
            : await _context.Courses
                .AsNoTracking()
                .Where(c => pagedUserIds.Contains(c.TeacherId))
                .OrderBy(c => c.Code)
                .Select(c => new TeacherCourseProjection
                {
                    UserId = c.TeacherId,
                    CourseId = c.Id,
                    Code = c.Code,
                    Title = c.Title,
                    ActiveEnrollmentsCount = c.Enrollments.Count
                })
                .ToListAsync();

        var assistedCourses = pagedUserIds.Count == 0
            ? new List<TeacherCourseProjection>()
            : await _context.CourseAssistants
                .AsNoTracking()
                .Where(ca => pagedUserIds.Contains(ca.AssistantId))
                .OrderBy(ca => ca.Course.Code)
                .Select(ca => new TeacherCourseProjection
                {
                    UserId = ca.AssistantId,
                    CourseId = ca.CourseId,
                    Code = ca.Course.Code,
                    Title = ca.Course.Title,
                    CanGrade = ca.CanGrade,
                    ActiveEnrollmentsCount = ca.Course.Enrollments.Count
                })
                .ToListAsync();

        var taughtLookup = taughtCourses.ToLookup(x => x.UserId);
        var assistedLookup = assistedCourses.ToLookup(x => x.UserId);

        var items = new List<AdminTeacherItemViewModel>(pagedUsers.Count);
        foreach (var u in pagedUsers)
        {
            var taught = taughtLookup[u.Id].ToList();
            var assisted = assistedLookup[u.Id].ToList();

            var chips = new List<TeacherCourseAssignmentChipViewModel>(taught.Count + assisted.Count);
            chips.AddRange(taught.Select(t => new TeacherCourseAssignmentChipViewModel
            {
                CourseId = t.CourseId,
                Code = t.Code,
                Title = t.Title,
                AssignmentType = "Instructor",
                CanGrade = true,
                ActiveEnrollmentsCount = t.ActiveEnrollmentsCount
            }));
            chips.AddRange(assisted.Select(a => new TeacherCourseAssignmentChipViewModel
            {
                CourseId = a.CourseId,
                Code = a.Code,
                Title = a.Title,
                AssignmentType = "TA",
                CanGrade = a.CanGrade,
                ActiveEnrollmentsCount = a.ActiveEnrollmentsCount
            }));

            var totalStudents = chips
                .GroupBy(c => c.CourseId)
                .Sum(g => g.Max(x => x.ActiveEnrollmentsCount));

            items.Add(new AdminTeacherItemViewModel
            {
                Id = u.Id,
                FullName = u.FullName ?? string.Empty,
                Email = u.Email ?? string.Empty,
                UniversityId = u.UniversityId,
                Role = roleByUserId.TryGetValue(u.Id, out var rName) ? rName : "Teacher",
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt,
                TaughtCoursesCount = taught.Count,
                AssistedCoursesCount = assisted.Count,
                TotalStudentsReached = totalStudents,
                AssignedCourses = chips
            });
        }

        return new AdminTeacherManagementViewModel
        {
            Items = items,
            TotalFaculty = allFacultyIds.Count,
            TotalTeachers = totalTeachers,
            TotalAssistants = totalAssistants,
            ActiveFaculty = activeFaculty,
            InactiveFaculty = allFacultyIds.Count - activeFaculty,
            TotalCourseAssignments = totalTaughtAssignments + totalAssistedAssignments,
            SelectedRole = selectedRole,
            Search = search?.Trim(),
            Status = status,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            FilteredTotalCount = filteredCount
        };
    }

    private sealed class TeacherCourseProjection
    {
        public string UserId { get; set; } = string.Empty;
        public int CourseId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public bool CanGrade { get; set; }
        public int ActiveEnrollmentsCount { get; set; }
    }

    public async Task<AdminAcademicOverviewViewModel> GetAcademicOverviewAsync()
    {
        var categories = await _context.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new AcademicCategoryItemViewModel
            {
                Id = c.Id,
                Name = c.Name,
                MajorsCount = c.Majors.Count,
                CoursesCount = c.Majors.SelectMany(m => m.Courses).Count()
            })
            .ToListAsync();

        var majors = await _context.Majors
            .AsNoTracking()
            .OrderBy(m => m.Category.Name)
            .ThenBy(m => m.Code)
            .Select(m => new AcademicMajorItemViewModel
            {
                Id = m.Id,
                Code = m.Code,
                Name = m.Name,
                CategoryId = m.CategoryId,
                CategoryName = m.Category.Name,
                CoursesCount = m.Courses.Count
            })
            .ToListAsync();

        var semesters = await _context.Semesters
            .AsNoTracking()
            .OrderByDescending(s => s.IsCurrent)
            .ThenByDescending(s => s.StartDate)
            .Select(s => new AcademicSemesterItemViewModel
            {
                Id = s.Id,
                Code = s.Code,
                Name = s.Name,
                StartDate = s.StartDate,
                EndDate = s.EndDate,
                IsCurrent = s.IsCurrent,
                CoursesCount = s.Courses.Count
            })
            .ToListAsync();

        var courses = await _context.Courses
            .AsNoTracking()
            .OrderBy(c => c.Code)
            .Select(c => new AcademicCurriculumCourseItemViewModel
            {
                CourseId = c.Id,
                Code = c.Code,
                Title = c.Title,
                TeacherName = c.Teacher != null ? c.Teacher.FullName : "Unassigned",
                TeacherAvatar = c.Teacher != null ? c.Teacher.Avatar : null,
                MajorCode = c.Major != null ? c.Major.Code : "GEN",
                MajorName = c.Major != null ? c.Major.Name : "General",
                SemesterCode = c.Semester != null ? c.Semester.Code : "TERM",
                SemesterName = c.Semester != null ? c.Semester.Name : "N/A",
                Status = c.Status,
                ChaptersCount = c.Chapters.Count,
                EnrollmentsCount = c.Enrollments.Count
            })
            .ToListAsync();

        var totalChapters = courses.Sum(c => c.ChaptersCount);

        return new AdminAcademicOverviewViewModel
        {
            TotalCategories = categories.Count,
            TotalMajors = majors.Count,
            TotalSemesters = semesters.Count,
            TotalCourses = courses.Count,
            PublishedCourses = courses.Count(c => c.Status == CourseStatus.Published),
            TotalChapters = totalChapters,
            CurrentSemester = semesters.FirstOrDefault(s => s.IsCurrent),
            Categories = categories,
            Majors = majors,
            Semesters = semesters,
            Courses = courses
        };
    }

    public async Task<AdminExamQuizOverviewViewModel> GetExamQuizOverviewAsync(
        string? search = null,
        int? courseId = null,
        string? status = null,
        int page = 1,
        int pageSize = 20)
    {
        var normalizedPageSize = Math.Clamp(pageSize, 1, 100);
        var normalizedPage = Math.Max(1, page);
        var selectedStatus = status switch
        {
            "Published" => "Published",
            "Draft" => "Draft",
            "NeedsGrading" => "NeedsGrading",
            _ => "All"
        };

        var stats = await _context.Quizzes
            .AsNoTracking()
            .Select(q => new
            {
                q.IsPublished,
                QuestionsCount = q.Questions.Count,
                SubmissionsCount = q.Submissions.Count,
                PassedCount = q.Submissions.Count(s => s.IsPassed),
                PendingCount = q.Submissions.Count(s => s.RequiresManualGrading && !s.IsManualGradingCompleted)
            })
            .ToListAsync();

        var totalQuizzes = stats.Count;
        var publishedQuizzes = stats.Count(x => x.IsPublished);
        var draftQuizzes = totalQuizzes - publishedQuizzes;
        var needsGradingQuizzes = stats.Count(x => x.PendingCount > 0);
        var totalQuestions = stats.Sum(x => x.QuestionsCount);
        var totalSubmissions = stats.Sum(x => x.SubmissionsCount);
        var totalPassed = stats.Sum(x => x.PassedCount);
        var pendingManualGradingCount = stats.Sum(x => x.PendingCount);
        var overallPassRate = totalSubmissions > 0
            ? (int)Math.Round((double)totalPassed / totalSubmissions * 100)
            : 0;

        var availableCourses = await _context.Courses
            .AsNoTracking()
            .OrderBy(c => c.Code)
            .Select(c => new ExamCourseFilterOptionViewModel
            {
                CourseId = c.Id,
                Code = c.Code,
                Title = c.Title
            })
            .ToListAsync();

        var query = _context.Quizzes.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(q =>
                q.CourseItem.Title.ToLower().Contains(term) ||
                q.CourseItem.Chapter.Title.ToLower().Contains(term) ||
                q.CourseItem.Chapter.Course.Title.ToLower().Contains(term) ||
                q.CourseItem.Chapter.Course.Code.ToLower().Contains(term));
        }

        if (courseId.HasValue && courseId.Value > 0)
        {
            query = query.Where(q => q.CourseItem.Chapter.CourseId == courseId.Value);
        }

        if (selectedStatus == "Published")
        {
            query = query.Where(q => q.IsPublished);
        }
        else if (selectedStatus == "Draft")
        {
            query = query.Where(q => !q.IsPublished);
        }
        else if (selectedStatus == "NeedsGrading")
        {
            query = query.Where(q => q.Submissions.Any(s => s.RequiresManualGrading && !s.IsManualGradingCompleted));
        }

        var filteredCount = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling((double)filteredCount / normalizedPageSize));
        if (normalizedPage > totalPages)
        {
            normalizedPage = totalPages;
        }

        var items = await query
            .OrderByDescending(q => q.Submissions.Count(s => s.RequiresManualGrading && !s.IsManualGradingCompleted))
            .ThenBy(q => q.CourseItem.Chapter.Course.Code)
            .ThenBy(q => q.CourseItem.Position)
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(q => new AdminExamQuizItemViewModel
            {
                QuizId = q.Id,
                CourseItemId = q.CourseItemId,
                Title = q.CourseItem.Title,
                ChapterTitle = q.CourseItem.Chapter.Title,
                CourseId = q.CourseItem.Chapter.CourseId,
                CourseCode = q.CourseItem.Chapter.Course.Code,
                CourseTitle = q.CourseItem.Chapter.Course.Title,
                TeacherName = q.CourseItem.Chapter.Course.Teacher != null
                    ? q.CourseItem.Chapter.Course.Teacher.FullName
                    : "Unassigned",
                IsPublished = q.IsPublished,
                TimeLimitMinutes = q.TimeLimitMinutes,
                MaxAttempts = q.MaxAttempts,
                PassingScore = q.PassingScore,
                QuestionsCount = q.Questions.Count,
                SubmissionsCount = q.Submissions.Count,
                PassedCount = q.Submissions.Count(s => s.IsPassed),
                PendingGradingCount = q.Submissions.Count(s => s.RequiresManualGrading && !s.IsManualGradingCompleted),
                AverageScore = q.Submissions.Any() ? q.Submissions.Average(s => s.Score) : 0.0
            })
            .ToListAsync();

        return new AdminExamQuizOverviewViewModel
        {
            TotalQuizzes = totalQuizzes,
            PublishedQuizzes = publishedQuizzes,
            DraftQuizzes = draftQuizzes,
            NeedsGradingQuizzes = needsGradingQuizzes,
            TotalQuestions = totalQuestions,
            TotalSubmissions = totalSubmissions,
            PendingManualGradingCount = pendingManualGradingCount,
            OverallPassRatePercent = overallPassRate,
            Search = search?.Trim(),
            CourseId = courseId,
            SelectedStatus = selectedStatus,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            FilteredTotalCount = filteredCount,
            AvailableCourses = availableCourses,
            Items = items
        };
    }
}
