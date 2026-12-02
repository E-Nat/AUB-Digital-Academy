using System.Globalization;
using System.Text;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace AUBDigitalAcademy.Services.Implementations;

public class AdminOperationsService : IAdminOperationsService
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration? _configuration;

    public AdminOperationsService(ApplicationDbContext context, IConfiguration? configuration = null)
    {
        _context = context;
        _configuration = configuration;
    }

    // =========================================================================
    // 1. REPORTS & ANALYTICS
    // =========================================================================

    public async Task<AdminReportsViewModel> GetReportsAsync(int? semesterId = null, int? majorId = null)
    {
        var semesterOptions = await _context.Semesters
            .AsNoTracking()
            .OrderByDescending(s => s.StartDate)
            .Select(s => new SelectListItem
            {
                Value = s.Id.ToString(),
                Text = $"{s.Name} ({s.Code})"
            })
            .ToListAsync();

        var majorOptions = await _context.Majors
            .AsNoTracking()
            .OrderBy(m => m.Name)
            .Select(m => new SelectListItem
            {
                Value = m.Id.ToString(),
                Text = $"{m.Name} ({m.Code})"
            })
            .ToListAsync();

        var courseQuery = _context.Courses.AsNoTracking().AsQueryable();
        if (semesterId.HasValue && semesterId.Value > 0)
        {
            courseQuery = courseQuery.Where(c => c.SemesterId == semesterId.Value);
        }
        if (majorId.HasValue && majorId.Value > 0)
        {
            courseQuery = courseQuery.Where(c => c.MajorId == majorId.Value);
        }

        var courseRows = await courseQuery
            .OrderBy(c => c.Code)
            .Select(c => new AdminCourseReportRowViewModel
            {
                CourseId = c.Id,
                CourseCode = c.Code,
                CourseTitle = c.Title,
                MajorName = c.Major != null ? c.Major.Name : "General",
                SemesterName = c.Semester != null ? c.Semester.Name : "N/A",
                TeacherName = c.Teacher != null ? c.Teacher.FullName : "Unassigned",
                Status = c.Status,
                EnrolledCount = c.Enrollments.Count,
                VideoLessonsCount = c.Chapters.SelectMany(ch => ch.CourseItems)
                    .Count(ci => ci.Type == ItemType.Lesson && ci.Lesson != null && ci.Lesson.VideoUrl != null && ci.Lesson.VideoUrl != ""),
                CompletedVideoRecordsCount = _context.VideoLessonProgresses
                    .Count(vp => vp.IsCompleted && vp.CourseItem.Chapter.CourseId == c.Id),
                QuizSubmissionsCount = c.Chapters.SelectMany(ch => ch.CourseItems)
                    .Where(ci => ci.Quiz != null)
                    .SelectMany(ci => ci.Quiz!.Submissions)
                    .Count(),
                PassedQuizCount = c.Chapters.SelectMany(ch => ch.CourseItems)
                    .Where(ci => ci.Quiz != null)
                    .SelectMany(ci => ci.Quiz!.Submissions)
                    .Count(qs => qs.IsPassed),
                GradedAssignmentsCount = c.Chapters.SelectMany(ch => ch.CourseItems)
                    .Where(ci => ci.Assignment != null)
                    .SelectMany(ci => ci.Assignment!.Submissions)
                    .Count(s => s.IsLatest && s.Status == SubmissionStatus.Graded),
                PassedAssignmentsCount = c.Chapters.SelectMany(ch => ch.CourseItems)
                    .Where(ci => ci.Assignment != null)
                    .SelectMany(ci => ci.Assignment!.Submissions)
                    .Count(s => s.IsLatest && s.Status == SubmissionStatus.Graded && s.Score.HasValue &&
                                s.Score.Value >= ((s.Assignment.MaxScore > 0 ? s.Assignment.MaxScore : 100.0) * 0.5))
            })
            .ToListAsync();

        var totalQuizzes = courseRows.Sum(r => r.QuizSubmissionsCount);
        var passedQuizzes = courseRows.Sum(r => r.PassedQuizCount);
        var totalAssignments = courseRows.Sum(r => r.GradedAssignmentsCount);
        var passedAssignments = courseRows.Sum(r => r.PassedAssignmentsCount);

        var majorBreakdown = courseRows
            .GroupBy(r => r.MajorName)
            .Select(g => new AdminMajorEnrollmentSummaryViewModel
            {
                MajorName = g.Key,
                CoursesCount = g.Count(),
                EnrollmentsCount = g.Sum(x => x.EnrolledCount)
            })
            .OrderByDescending(m => m.EnrollmentsCount)
            .ToList();

        var since7d = DateTime.UtcNow.AddDays(-7);
        int logins7d = await _context.LoginHistories
            .AsNoTracking()
            .CountAsync(l => l.IsSuccess && l.AttemptedAtUtc >= since7d);

        return new AdminReportsViewModel
        {
            SelectedSemesterId = semesterId,
            SelectedMajorId = majorId,
            SemesterOptions = semesterOptions,
            MajorOptions = majorOptions,
            TotalCourses = courseRows.Count,
            TotalEnrollments = courseRows.Sum(r => r.EnrolledCount),
            TotalQuizSubmissions = totalQuizzes,
            OverallQuizPassRate = totalQuizzes > 0 ? (int)Math.Round((double)passedQuizzes / totalQuizzes * 100) : 0,
            TotalGradedAssignments = totalAssignments,
            OverallAssignmentPassRate = totalAssignments > 0 ? (int)Math.Round((double)passedAssignments / totalAssignments * 100) : 0,
            CompletedVideoProgressRecords = courseRows.Sum(r => r.CompletedVideoRecordsCount),
            LoginsLast7Days = logins7d,
            MajorBreakdown = majorBreakdown,
            CourseReports = courseRows
        };
    }

    public async Task<string> ExportReportsCsvAsync(int? semesterId = null, int? majorId = null)
    {
        var report = await GetReportsAsync(semesterId, majorId);
        var sb = new StringBuilder();
        sb.AppendLine("CourseCode,CourseTitle,Major,Semester,Instructor,Status,EnrolledStudents,VideoLessons,CompletedVideoRecords,QuizSubmissions,QuizPassRatePct,GradedAssignments,AssignmentPassRatePct");

        foreach (var row in report.CourseReports)
        {
            sb.AppendLine(string.Join(",",
                EscapeCsv(row.CourseCode),
                EscapeCsv(row.CourseTitle),
                EscapeCsv(row.MajorName),
                EscapeCsv(row.SemesterName),
                EscapeCsv(row.TeacherName),
                EscapeCsv(row.Status.ToString()),
                row.EnrolledCount.ToString(CultureInfo.InvariantCulture),
                row.VideoLessonsCount.ToString(CultureInfo.InvariantCulture),
                row.CompletedVideoRecordsCount.ToString(CultureInfo.InvariantCulture),
                row.QuizSubmissionsCount.ToString(CultureInfo.InvariantCulture),
                row.QuizPassRate.ToString(CultureInfo.InvariantCulture),
                row.GradedAssignmentsCount.ToString(CultureInfo.InvariantCulture),
                row.AssignmentPassRate.ToString(CultureInfo.InvariantCulture)));
        }

        return sb.ToString();
    }

    private static string EscapeCsv(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length > 0 && (text[0] == '=' || text[0] == '+' || text[0] == '-' || text[0] == '@' || text[0] == '\t' || text[0] == '\r'))
        {
            text = "'" + text;
        }
        return $"\"{text.Replace("\"", "\"\"")}\"";
    }

    // =========================================================================
    // 2. SYSTEM SETTINGS & LOOKUPS
    // =========================================================================

    private async Task EnsureDefaultSettingsAndLookupsAsync()
    {
        var defaultSettings = new (string Key, string Value, string Category, string Desc)[]
        {
            ("InstitutionName", "AUB Digital Academy", "Portal", "Institutional portal display name"),
            ("SupportEmail", "support@aub.edu", "Portal", "Official student & faculty support email"),
            ("DefaultQuizMaxAttempts", "3", "Academic", "Default maximum quiz attempts allowed for new quizzes"),
            ("DefaultPassThresholdPercent", "50", "Academic", "Institutional minimum percentage required to pass assessments"),
            ("AllowStudentSelfRegistration", "true", "Security", "Allow new students to self-register using Student ID and Telegram 2FA"),
            ("MaintenanceBannerText", "", "Portal", "Optional global maintenance notice banner")
        };

        var existingKeys = await _context.SystemSettings
            .Select(s => s.SettingKey)
            .ToHashSetAsync(StringComparer.OrdinalIgnoreCase);

        bool changed = false;
        foreach (var (key, val, cat, desc) in defaultSettings)
        {
            if (!existingKeys.Contains(key))
            {
                _context.SystemSettings.Add(new SystemSetting
                {
                    SettingKey = key,
                    SettingValue = val,
                    Category = cat,
                    Description = desc,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                changed = true;
            }
        }

        var defaultLookups = new (string Group, string Code, string Display, string Desc, int Order)[]
        {
            ("ItemTypes", "Lesson", "Video / Reading Lesson", "Instructional lesson unit with optional video and rich text", 1),
            ("ItemTypes", "Book", "PDF Book / Resource", "Uploaded PDF textbook or reading material", 2),
            ("ItemTypes", "Quiz", "Timed Assessment Quiz", "Online quiz supporting multiple-choice and essay questions", 3),
            ("ItemTypes", "Assignment", "Graded Assignment", "Multi-file or text homework submission item", 4),
            ("ViewAnswerType", "AfterAllAttemptsExhausted", "After All Attempts Exhausted", "Reveal correct quiz answers only after student completes all permitted attempts", 1),
            ("ViewAnswerType", "Never", "Scores Only (Hide Answer Key)", "Show points earned without exposing answer key", 2),
            ("ViewAnswerType", "ImmediateAfterSubmission", "Immediate After Submission", "Display answer key immediately upon submission", 3)
        };

        var existingLookups = await _context.SystemLookupItems
            .Select(l => l.GroupName + ":" + l.Code)
            .ToHashSetAsync(StringComparer.OrdinalIgnoreCase);

        foreach (var (grp, code, display, desc, order) in defaultLookups)
        {
            if (!existingLookups.Contains($"{grp}:{code}"))
            {
                _context.SystemLookupItems.Add(new SystemLookupItem
                {
                    GroupName = grp,
                    Code = code,
                    DisplayName = display,
                    Description = desc,
                    SortOrder = order,
                    IsActive = true
                });
                changed = true;
            }
        }

        if (changed)
        {
            await _context.SaveChangesAsync();
        }
    }

    public async Task<AdminSettingsViewModel> GetSettingsAsync()
    {
        await EnsureDefaultSettingsAndLookupsAsync();

        var settings = await _context.SystemSettings.AsNoTracking().ToListAsync();
        var map = settings.ToDictionary(s => s.SettingKey, s => s.SettingValue, StringComparer.OrdinalIgnoreCase);

        var currentSemester = await _context.Semesters
            .AsNoTracking()
            .Where(s => s.IsCurrent)
            .Select(s => s.Name)
            .FirstOrDefaultAsync();

        var lookups = await _context.SystemLookupItems
            .AsNoTracking()
            .OrderBy(l => l.GroupName)
            .ThenBy(l => l.SortOrder)
            .Select(l => new SystemLookupItemViewModel
            {
                Id = l.Id,
                GroupName = l.GroupName,
                Code = l.Code,
                DisplayName = l.DisplayName,
                Description = l.Description,
                SortOrder = l.SortOrder,
                IsActive = l.IsActive
            })
            .ToListAsync();

        bool telegramConfigured = !string.IsNullOrWhiteSpace(_configuration?["Telegram:BotToken"])
                                  || !string.IsNullOrWhiteSpace(_configuration?["Telegram:BotUsername"]);
        bool googleConfigured = !string.IsNullOrWhiteSpace(_configuration?["Authentication:Google:ClientId"]);

        return new AdminSettingsViewModel
        {
            InstitutionName = map.GetValueOrDefault("InstitutionName", "AUB Digital Academy"),
            SupportEmail = map.GetValueOrDefault("SupportEmail", "support@aub.edu"),
            DefaultQuizMaxAttempts = int.TryParse(map.GetValueOrDefault("DefaultQuizMaxAttempts", "3"), out var maxAtt) ? maxAtt : 3,
            DefaultPassThresholdPercent = int.TryParse(map.GetValueOrDefault("DefaultPassThresholdPercent", "50"), out var passPct) ? passPct : 50,
            AllowStudentSelfRegistration = !bool.TryParse(map.GetValueOrDefault("AllowStudentSelfRegistration", "true"), out var allowReg) || allowReg,
            MaintenanceBannerText = map.GetValueOrDefault("MaintenanceBannerText", ""),
            IsTelegramBotConfigured = telegramConfigured,
            IsGoogleOAuthConfigured = googleConfigured,
            CurrentSemesterName = currentSemester ?? "None Active",
            LastUpdatedAtUtc = settings.Any() ? settings.Max(s => s.UpdatedAtUtc) : null,
            Lookups = lookups
        };
    }

    public async Task<AdminOperationResult> UpdateSettingsAsync(AdminSettingsViewModel model, string? adminUserId)
    {
        if (model == null || string.IsNullOrWhiteSpace(model.InstitutionName) || string.IsNullOrWhiteSpace(model.SupportEmail))
        {
            return new AdminOperationResult(false, "Institution name and support email are required.");
        }

        await EnsureDefaultSettingsAndLookupsAsync();

        var updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["InstitutionName"] = model.InstitutionName.Trim(),
            ["SupportEmail"] = model.SupportEmail.Trim(),
            ["DefaultQuizMaxAttempts"] = Math.Clamp(model.DefaultQuizMaxAttempts, 1, 20).ToString(CultureInfo.InvariantCulture),
            ["DefaultPassThresholdPercent"] = Math.Clamp(model.DefaultPassThresholdPercent, 1, 100).ToString(CultureInfo.InvariantCulture),
            ["AllowStudentSelfRegistration"] = model.AllowStudentSelfRegistration ? "true" : "false",
            ["MaintenanceBannerText"] = (model.MaintenanceBannerText ?? string.Empty).Trim()
        };

        var rows = await _context.SystemSettings.ToListAsync();
        var now = DateTime.UtcNow;

        foreach (var kvp in updates)
        {
            var row = rows.FirstOrDefault(r => string.Equals(r.SettingKey, kvp.Key, StringComparison.OrdinalIgnoreCase));
            if (row == null)
            {
                _context.SystemSettings.Add(new SystemSetting
                {
                    SettingKey = kvp.Key,
                    SettingValue = kvp.Value,
                    UpdatedAtUtc = now,
                    UpdatedById = adminUserId
                });
            }
            else
            {
                row.SettingValue = kvp.Value;
                row.UpdatedAtUtc = now;
                row.UpdatedById = adminUserId;
            }
        }

        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, "System settings updated successfully.");
    }

    public async Task<AdminOperationResult> ToggleLookupItemAsync(int id)
    {
        var item = await _context.SystemLookupItems.FindAsync(id);
        if (item == null)
        {
            return new AdminOperationResult(false, "Lookup item not found.");
        }

        item.IsActive = !item.IsActive;
        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, $"Lookup '{item.DisplayName}' marked {(item.IsActive ? "Active" : "Inactive")}.", item.Id);
    }

    public async Task<AdminOperationResult> AddLookupItemAsync(string groupName, string code, string displayName, string? description)
    {
        var grp = groupName?.Trim() ?? string.Empty;
        var cd = code?.Trim() ?? string.Empty;
        var disp = displayName?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(grp) || string.IsNullOrWhiteSpace(cd) || string.IsNullOrWhiteSpace(disp))
        {
            return new AdminOperationResult(false, "Group name, code, and display name are required.");
        }

        if (await _context.SystemLookupItems.AnyAsync(l => l.GroupName == grp && l.Code == cd))
        {
            return new AdminOperationResult(false, $"Lookup code '{cd}' already exists under '{grp}'.");
        }

        int maxOrder = await _context.SystemLookupItems
            .Where(l => l.GroupName == grp)
            .MaxAsync(l => (int?)l.SortOrder) ?? 0;

        var entity = new SystemLookupItem
        {
            GroupName = grp,
            Code = cd,
            DisplayName = disp,
            Description = description?.Trim(),
            SortOrder = maxOrder + 1,
            IsActive = true
        };
        _context.SystemLookupItems.Add(entity);
        await _context.SaveChangesAsync();

        return new AdminOperationResult(true, $"Lookup item '{disp}' added.", entity.Id);
    }

    // =========================================================================
    // 3. ACADEMIC SCHEDULE
    // =========================================================================

    public async Task<AdminScheduleViewModel> GetScheduleAsync(int? semesterId = null, DayOfWeek? dayOfWeek = null, ScheduleSessionType? sessionType = null)
    {
        var semesterOptions = await _context.Semesters
            .AsNoTracking()
            .OrderByDescending(s => s.StartDate)
            .Select(s => new SelectListItem
            {
                Value = s.Id.ToString(),
                Text = $"{s.Name} ({s.Code})" + (s.IsCurrent ? " [Current]" : "")
            })
            .ToListAsync();

        var courseOptions = await _context.Courses
            .AsNoTracking()
            .OrderBy(c => c.Code)
            .Select(c => new SelectListItem
            {
                Value = c.Id.ToString(),
                Text = $"{c.Code} — {c.Title}"
            })
            .ToListAsync();

        var query = _context.CourseSchedules.AsNoTracking().AsQueryable();

        if (semesterId.HasValue && semesterId.Value > 0)
        {
            query = query.Where(s => s.Course.SemesterId == semesterId.Value);
        }
        if (dayOfWeek.HasValue)
        {
            query = query.Where(s => s.DayOfWeek == dayOfWeek.Value);
        }
        if (sessionType.HasValue)
        {
            query = query.Where(s => s.SessionType == sessionType.Value);
        }

        var sessions = await query
            .OrderBy(s => s.DayOfWeek)
            .ThenBy(s => s.StartTime)
            .Select(s => new AdminScheduleItemViewModel
            {
                Id = s.Id,
                CourseId = s.CourseId,
                CourseCode = s.Course.Code,
                CourseTitle = s.Course.Title,
                TeacherName = s.Course.Teacher != null ? s.Course.Teacher.FullName : "Unassigned",
                SemesterName = s.Course.Semester != null ? s.Course.Semester.Name : "N/A",
                SessionType = s.SessionType,
                DayOfWeek = s.DayOfWeek,
                StartTime = s.StartTime,
                EndTime = s.EndTime,
                RoomOrLink = s.RoomOrLink,
                Notes = s.Notes,
                SpecificDate = s.SpecificDate,
                IsActive = s.IsActive
            })
            .ToListAsync();

        return new AdminScheduleViewModel
        {
            SelectedSemesterId = semesterId,
            SelectedDayOfWeek = dayOfWeek,
            SelectedSessionType = sessionType,
            SemesterOptions = semesterOptions,
            CourseOptions = courseOptions,
            Sessions = sessions
        };
    }

    public async Task<AdminOperationResult> CreateScheduleSessionAsync(CreateScheduleInputModel input)
    {
        if (input == null || input.CourseId <= 0 || string.IsNullOrWhiteSpace(input.RoomOrLink))
        {
            return new AdminOperationResult(false, "Course and room/link are required.");
        }

        if (input.EndTime <= input.StartTime)
        {
            return new AdminOperationResult(false, "End time must be after start time.");
        }

        if (!await _context.Courses.AnyAsync(c => c.Id == input.CourseId))
        {
            return new AdminOperationResult(false, "Selected course not found.");
        }

        var entity = new CourseSchedule
        {
            CourseId = input.CourseId,
            SessionType = input.SessionType,
            DayOfWeek = input.DayOfWeek,
            StartTime = input.StartTime,
            EndTime = input.EndTime,
            RoomOrLink = input.RoomOrLink.Trim(),
            Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim(),
            SpecificDate = input.SpecificDate,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.CourseSchedules.Add(entity);
        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, "Schedule session added successfully.", entity.Id);
    }

    public async Task<AdminOperationResult> ToggleScheduleSessionAsync(int id)
    {
        var session = await _context.CourseSchedules.FindAsync(id);
        if (session == null)
        {
            return new AdminOperationResult(false, "Schedule session not found.");
        }

        session.IsActive = !session.IsActive;
        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, $"Schedule session {(session.IsActive ? "activated" : "paused")}.", session.Id);
    }

    public async Task<AdminOperationResult> DeleteScheduleSessionAsync(int id)
    {
        var session = await _context.CourseSchedules.FindAsync(id);
        if (session == null)
        {
            return new AdminOperationResult(false, "Schedule session not found.");
        }

        _context.CourseSchedules.Remove(session);
        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, "Schedule session deleted.");
    }

    // =========================================================================
    // 4. BILLING & INVOICES
    // =========================================================================

    public async Task<AdminInvoicesViewModel> GetInvoicesPagedAsync(
        string? search = null,
        InvoiceStatus? status = null,
        int? semesterId = null,
        int page = 1,
        int pageSize = 20)
    {
        int normalizedPageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);
        int normalizedPage = Math.Max(1, page);

        var stats = await _context.StudentInvoices
            .AsNoTracking()
            .Where(i => i.Status != InvoiceStatus.Cancelled)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalBilled = g.Sum(x => x.AmountDue),
                TotalCollected = g.Sum(x => x.AmountPaid),
                OpenCount = g.Count(x => x.Status != InvoiceStatus.Paid)
            })
            .FirstOrDefaultAsync();

        var query = _context.StudentInvoices.AsNoTracking().AsQueryable();
        if (status.HasValue)
        {
            query = query.Where(i => i.Status == status.Value);
        }
        if (semesterId.HasValue && semesterId.Value > 0)
        {
            query = query.Where(i => i.SemesterId == semesterId.Value);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(i =>
                i.InvoiceNumber.Contains(term) ||
                i.Description.Contains(term) ||
                i.Student.FullName.Contains(term) ||
                (i.Student.UniversityId != null && i.Student.UniversityId.Contains(term)) ||
                (i.Student.Email != null && i.Student.Email.Contains(term)));
        }

        int filteredCount = await query.CountAsync();
        int totalPages = Math.Max(1, (int)Math.Ceiling((double)filteredCount / normalizedPageSize));
        if (normalizedPage > totalPages) normalizedPage = totalPages;

        var items = await query
            .OrderByDescending(i => i.IssuedAtUtc)
            .ThenByDescending(i => i.Id)
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(i => new AdminInvoiceItemViewModel
            {
                Id = i.Id,
                InvoiceNumber = i.InvoiceNumber,
                StudentId = i.StudentId,
                StudentName = i.Student.FullName,
                StudentUniversityId = i.Student.UniversityId,
                StudentEmail = i.Student.Email,
                SemesterId = i.SemesterId,
                SemesterName = i.Semester.Name,
                Description = i.Description,
                AmountDue = i.AmountDue,
                AmountPaid = i.AmountPaid,
                DueDate = i.DueDate,
                Status = i.Status,
                IssuedAtUtc = i.IssuedAtUtc
            })
            .ToListAsync();

        return new AdminInvoicesViewModel
        {
            Search = search?.Trim(),
            SelectedStatus = status,
            SelectedSemesterId = semesterId,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            FilteredTotalCount = filteredCount,
            TotalBilledAmount = stats?.TotalBilled ?? 0m,
            TotalCollectedAmount = stats?.TotalCollected ?? 0m,
            OpenInvoicesCount = stats?.OpenCount ?? 0,
            SemesterOptions = await GetSemesterSelectListAsync(),
            StudentOptions = await GetUsersByRoleSelectListAsync("Student"),
            Items = items
        };
    }

    public async Task<AdminOperationResult> CreateInvoiceAsync(CreateInvoiceInputModel input, string? adminUserId)
    {
        if (input == null || string.IsNullOrWhiteSpace(input.StudentId) || input.SemesterId <= 0 || input.AmountDue <= 0)
        {
            return new AdminOperationResult(false, "Student, semester, and a positive amount are required.");
        }

        if (!await _context.Users.AnyAsync(u => u.Id == input.StudentId))
        {
            return new AdminOperationResult(false, "Selected student account not found.");
        }

        if (!await _context.Semesters.AnyAsync(s => s.Id == input.SemesterId))
        {
            return new AdminOperationResult(false, "Selected semester not found.");
        }

        var invoice = new StudentInvoice
        {
            InvoiceNumber = GenerateDocumentNumber("INV"),
            StudentId = input.StudentId,
            SemesterId = input.SemesterId,
            Description = string.IsNullOrWhiteSpace(input.Description) ? "Tuition Invoice" : input.Description.Trim(),
            AmountDue = decimal.Round(input.AmountDue, 2),
            AmountPaid = 0m,
            DueDate = input.DueDate.Date,
            Status = InvoiceStatus.Issued,
            IssuedAtUtc = DateTime.UtcNow,
            CreatedById = adminUserId
        };

        _context.StudentInvoices.Add(invoice);
        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, $"Invoice '{invoice.InvoiceNumber}' issued successfully.", invoice.Id);
    }

    public async Task<AdminOperationResult> GenerateSemesterInvoicesAsync(
        int semesterId,
        decimal amountDue,
        string? description,
        DateTime dueDate,
        string? adminUserId)
    {
        if (semesterId <= 0 || amountDue <= 0)
        {
            return new AdminOperationResult(false, "Valid semester and positive tuition amount are required.");
        }

        var semester = await _context.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == semesterId);
        if (semester == null)
        {
            return new AdminOperationResult(false, "Selected semester not found.");
        }

        var enrolledStudentIds = await _context.Enrollments
            .AsNoTracking()
            .Where(e => e.Course.SemesterId == semesterId)
            .Select(e => e.StudentId)
            .Distinct()
            .ToListAsync();

        if (!enrolledStudentIds.Any())
        {
            return new AdminOperationResult(false, "No enrolled students found for the selected semester.");
        }

        var existingStudentIds = await _context.StudentInvoices
            .AsNoTracking()
            .Where(i => i.SemesterId == semesterId && i.Status != InvoiceStatus.Cancelled)
            .Select(i => i.StudentId)
            .ToHashSetAsync();

        int createdCount = 0;
        string finalDesc = string.IsNullOrWhiteSpace(description) ? $"{semester.Name} Tuition Fee" : description.Trim();
        var now = DateTime.UtcNow;

        foreach (var studentId in enrolledStudentIds)
        {
            if (existingStudentIds.Contains(studentId))
            {
                continue;
            }

            _context.StudentInvoices.Add(new StudentInvoice
            {
                InvoiceNumber = GenerateDocumentNumber("INV"),
                StudentId = studentId,
                SemesterId = semesterId,
                Description = finalDesc,
                AmountDue = decimal.Round(amountDue, 2),
                AmountPaid = 0m,
                DueDate = dueDate.Date,
                Status = InvoiceStatus.Issued,
                IssuedAtUtc = now,
                CreatedById = adminUserId
            });
            createdCount++;
        }

        if (createdCount == 0)
        {
            return new AdminOperationResult(false, "All enrolled students in this semester already have active invoices.");
        }

        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, $"Generated {createdCount} invoice(s) for {semester.Name}.");
    }

    public async Task<AdminOperationResult> CancelInvoiceAsync(int id)
    {
        var invoice = await _context.StudentInvoices.FindAsync(id);
        if (invoice == null)
        {
            return new AdminOperationResult(false, "Invoice not found.");
        }

        if (invoice.AmountPaid > 0m)
        {
            return new AdminOperationResult(false, "Cannot cancel an invoice that already has completed payments recorded.");
        }

        invoice.Status = InvoiceStatus.Cancelled;
        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, $"Invoice '{invoice.InvoiceNumber}' cancelled.", invoice.Id);
    }

    // =========================================================================
    // 5. FEE PAYMENTS
    // =========================================================================

    public async Task<AdminPaymentsViewModel> GetPaymentsPagedAsync(
        string? search = null,
        PaymentStatus? status = null,
        PaymentMethod? method = null,
        int page = 1,
        int pageSize = 20)
    {
        int normalizedPageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);
        int normalizedPage = Math.Max(1, page);

        var stats = await _context.PaymentTransactions
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                CompletedAmount = g.Where(p => p.Status == PaymentStatus.Completed).Sum(p => p.Amount),
                PendingAmount = g.Where(p => p.Status == PaymentStatus.Pending).Sum(p => p.Amount),
                RefundedAmount = g.Where(p => p.Status == PaymentStatus.Refunded).Sum(p => p.Amount),
                CompletedCount = g.Count(p => p.Status == PaymentStatus.Completed)
            })
            .FirstOrDefaultAsync();

        var query = _context.PaymentTransactions.AsNoTracking().AsQueryable();
        if (status.HasValue)
        {
            query = query.Where(p => p.Status == status.Value);
        }
        if (method.HasValue)
        {
            query = query.Where(p => p.Method == method.Value);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(p =>
                p.ReferenceNumber.Contains(term) ||
                p.Student.FullName.Contains(term) ||
                (p.Student.UniversityId != null && p.Student.UniversityId.Contains(term)) ||
                (p.StudentInvoice != null && p.StudentInvoice.InvoiceNumber.Contains(term)));
        }

        int filteredCount = await query.CountAsync();
        int totalPages = Math.Max(1, (int)Math.Ceiling((double)filteredCount / normalizedPageSize));
        if (normalizedPage > totalPages) normalizedPage = totalPages;

        var items = await query
            .OrderByDescending(p => p.PaidAtUtc)
            .ThenByDescending(p => p.Id)
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(p => new AdminPaymentItemViewModel
            {
                Id = p.Id,
                ReferenceNumber = p.ReferenceNumber,
                StudentId = p.StudentId,
                StudentName = p.Student.FullName,
                StudentUniversityId = p.Student.UniversityId,
                StudentInvoiceId = p.StudentInvoiceId,
                InvoiceNumber = p.StudentInvoice != null ? p.StudentInvoice.InvoiceNumber : null,
                Amount = p.Amount,
                Method = p.Method,
                Status = p.Status,
                Notes = p.Notes,
                PaidAtUtc = p.PaidAtUtc,
                RecordedByName = p.RecordedBy != null ? p.RecordedBy.FullName : "System"
            })
            .ToListAsync();

        var openInvoices = await _context.StudentInvoices
            .AsNoTracking()
            .Where(i => i.Status != InvoiceStatus.Cancelled && i.Status != InvoiceStatus.Paid)
            .OrderByDescending(i => i.IssuedAtUtc)
            .Select(i => new SelectListItem
            {
                Value = i.Id.ToString(),
                Text = $"{i.InvoiceNumber} — {i.Student.FullName} (Bal: ${(i.AmountDue - i.AmountPaid):N2})"
            })
            .ToListAsync();

        return new AdminPaymentsViewModel
        {
            Search = search?.Trim(),
            SelectedStatus = status,
            SelectedMethod = method,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            FilteredTotalCount = filteredCount,
            TotalCompletedAmount = stats?.CompletedAmount ?? 0m,
            TotalPendingAmount = stats?.PendingAmount ?? 0m,
            TotalRefundedAmount = stats?.RefundedAmount ?? 0m,
            CompletedTransactionsCount = stats?.CompletedCount ?? 0,
            StudentOptions = await GetUsersByRoleSelectListAsync("Student"),
            OpenInvoiceOptions = openInvoices,
            Items = items
        };
    }

    public async Task<AdminOperationResult> RecordPaymentAsync(RecordPaymentInputModel input, string? adminUserId)
    {
        if (input == null || input.Amount <= 0)
        {
            return new AdminOperationResult(false, "Payment amount must be greater than zero.");
        }

        string targetStudentId = input.StudentId?.Trim() ?? string.Empty;
        StudentInvoice? linkedInvoice = null;

        if (input.StudentInvoiceId.HasValue && input.StudentInvoiceId.Value > 0)
        {
            linkedInvoice = await _context.StudentInvoices.FirstOrDefaultAsync(i => i.Id == input.StudentInvoiceId.Value);
            if (linkedInvoice == null)
            {
                return new AdminOperationResult(false, "Linked invoice not found.");
            }
            if (linkedInvoice.Status == InvoiceStatus.Cancelled)
            {
                return new AdminOperationResult(false, "Cannot record a payment against a cancelled invoice.");
            }
            targetStudentId = linkedInvoice.StudentId;
        }

        if (string.IsNullOrWhiteSpace(targetStudentId) || !await _context.Users.AnyAsync(u => u.Id == targetStudentId))
        {
            return new AdminOperationResult(false, "Valid student account is required.");
        }

        await using var tx = await _context.Database.BeginTransactionAsync();

        var payment = new PaymentTransaction
        {
            ReferenceNumber = GenerateDocumentNumber("PAY"),
            StudentId = targetStudentId,
            StudentInvoiceId = linkedInvoice?.Id,
            Amount = decimal.Round(input.Amount, 2),
            Method = input.Method,
            Status = input.Status,
            Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim(),
            PaidAtUtc = DateTime.UtcNow,
            RecordedById = adminUserId
        };

        _context.PaymentTransactions.Add(payment);
        await _context.SaveChangesAsync();

        if (linkedInvoice != null)
        {
            await RecalculateInvoiceBalanceAsync(linkedInvoice);
            await _context.SaveChangesAsync();
        }

        await tx.CommitAsync();
        return new AdminOperationResult(true, $"Payment '{payment.ReferenceNumber}' recorded.", payment.Id);
    }

    public async Task<AdminOperationResult> UpdatePaymentStatusAsync(int id, PaymentStatus status)
    {
        var payment = await _context.PaymentTransactions
            .Include(p => p.StudentInvoice)
            .FirstOrDefaultAsync(p => p.Id == id);
        if (payment == null)
        {
            return new AdminOperationResult(false, "Payment transaction not found.");
        }

        await using var tx = await _context.Database.BeginTransactionAsync();
        payment.Status = status;
        await _context.SaveChangesAsync();

        if (payment.StudentInvoice != null)
        {
            await RecalculateInvoiceBalanceAsync(payment.StudentInvoice);
            await _context.SaveChangesAsync();
        }

        await tx.CommitAsync();
        return new AdminOperationResult(true, $"Payment '{payment.ReferenceNumber}' status updated to {status}.", payment.Id);
    }

    private async Task RecalculateInvoiceBalanceAsync(StudentInvoice invoice)
    {
        var completedTotal = await _context.PaymentTransactions
            .Where(p => p.StudentInvoiceId == invoice.Id && p.Status == PaymentStatus.Completed)
            .SumAsync(p => (decimal?)p.Amount) ?? 0m;

        invoice.AmountPaid = decimal.Round(completedTotal, 2);
        if (invoice.Status != InvoiceStatus.Cancelled)
        {
            if (invoice.AmountPaid >= invoice.AmountDue && invoice.AmountDue > 0)
            {
                invoice.Status = InvoiceStatus.Paid;
            }
            else if (invoice.AmountPaid > 0)
            {
                invoice.Status = InvoiceStatus.PartiallyPaid;
            }
            else
            {
                invoice.Status = invoice.DueDate.Date < DateTime.UtcNow.Date
                    ? InvoiceStatus.Overdue
                    : InvoiceStatus.Issued;
            }
        }
    }

    public async Task<List<StudentSearchResultViewModel>> SearchStudentsForPaymentAsync(
        string? term = null,
        string? studentId = null,
        int maxResults = 25)
    {
        int capped = Math.Clamp(maxResults, 1, 50);

        var studentQuery =
            from ur in _context.UserRoles.AsNoTracking()
            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            join u in _context.Users.AsNoTracking() on ur.UserId equals u.Id
            where r.Name == "Student" && u.IsActive
            select u;

        if (!string.IsNullOrWhiteSpace(studentId))
        {
            string exactId = studentId.Trim();
            studentQuery = studentQuery.Where(u => u.Id == exactId);
        }
        else if (!string.IsNullOrWhiteSpace(term))
        {
            string trimmed = term.Trim();
            studentQuery = studentQuery.Where(u =>
                u.FullName.Contains(trimmed) ||
                (u.UniversityId != null && u.UniversityId.Contains(trimmed)) ||
                (u.Email != null && u.Email.Contains(trimmed)));
        }

        var students = await studentQuery
            .OrderBy(u => u.FullName)
            .Take(capped)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.UniversityId,
                u.Email
            })
            .ToListAsync();

        if (students.Count == 0)
        {
            return new List<StudentSearchResultViewModel>();
        }

        var matchedIds = students.Select(s => s.Id).ToList();
        var openInvoices = await _context.StudentInvoices
            .AsNoTracking()
            .Where(i => matchedIds.Contains(i.StudentId)
                && i.Status != InvoiceStatus.Cancelled
                && i.Status != InvoiceStatus.Paid)
            .OrderByDescending(i => i.IssuedAtUtc)
            .Select(i => new
            {
                i.StudentId,
                i.Id,
                i.InvoiceNumber,
                SemesterName = i.Semester.Name,
                BalanceRemaining = i.AmountDue - i.AmountPaid
            })
            .ToListAsync();

        var invoiceLookup = openInvoices
            .GroupBy(i => i.StudentId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => new StudentOpenInvoiceSummaryViewModel
                {
                    Id = x.Id,
                    InvoiceNumber = x.InvoiceNumber,
                    SemesterName = x.SemesterName,
                    BalanceRemaining = Math.Max(0m, x.BalanceRemaining)
                }).ToList());

        return students.Select(s =>
        {
            string identifier = !string.IsNullOrWhiteSpace(s.UniversityId) ? s.UniversityId! : (s.Email ?? s.Id);
            return new StudentSearchResultViewModel
            {
                Id = s.Id,
                FullName = s.FullName,
                UniversityId = s.UniversityId,
                Email = s.Email,
                DisplayLabel = $"{s.FullName} ({identifier})",
                OpenInvoices = invoiceLookup.TryGetValue(s.Id, out var list) ? list : new()
            };
        }).ToList();
    }

    // =========================================================================
    // 6. TEACHER & TA PAYROLL
    // =========================================================================

    public async Task<AdminPayrollViewModel> GetPayrollPagedAsync(
        int? periodYear = null,
        int? periodMonth = null,
        PayrollStatus? status = null,
        string? search = null,
        int page = 1,
        int pageSize = 20)
    {
        int normalizedPageSize = pageSize <= 0 ? 20 : Math.Min(pageSize, 100);
        int normalizedPage = Math.Max(1, page);
        int year = periodYear.GetValueOrDefault(DateTime.UtcNow.Year);
        if (year < 2020 || year > 2100) year = DateTime.UtcNow.Year;

        var periodBaseQuery = _context.PayrollRecords
            .AsNoTracking()
            .Where(pr => pr.PeriodYear == year && (!periodMonth.HasValue || periodMonth.Value <= 0 || pr.PeriodMonth == periodMonth.Value));

        var stats = await periodBaseQuery
            .Where(pr => pr.Status != PayrollStatus.Cancelled)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalNet = g.Sum(x => x.NetPay),
                TotalPaid = g.Where(x => x.Status == PayrollStatus.Paid).Sum(x => x.NetPay),
                PendingCount = g.Count(x => x.Status == PayrollStatus.Pending || x.Status == PayrollStatus.Approved),
                PaidCount = g.Count(x => x.Status == PayrollStatus.Paid)
            })
            .FirstOrDefaultAsync();

        var query = periodBaseQuery;
        if (status.HasValue)
        {
            query = query.Where(pr => pr.Status == status.Value);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(pr =>
                pr.StaffUser.FullName.Contains(term) ||
                (pr.StaffUser.Email != null && pr.StaffUser.Email.Contains(term)) ||
                (pr.StaffUser.UniversityId != null && pr.StaffUser.UniversityId.Contains(term)));
        }

        int filteredCount = await query.CountAsync();
        int totalPages = Math.Max(1, (int)Math.Ceiling((double)filteredCount / normalizedPageSize));
        if (normalizedPage > totalPages) normalizedPage = totalPages;

        var items = await query
            .OrderByDescending(pr => pr.PeriodYear)
            .ThenByDescending(pr => pr.PeriodMonth)
            .ThenBy(pr => pr.StaffUser.FullName)
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(pr => new AdminPayrollItemViewModel
            {
                Id = pr.Id,
                StaffUserId = pr.StaffUserId,
                StaffName = pr.StaffUser.FullName,
                StaffEmail = pr.StaffUser.Email,
                StaffUniversityId = pr.StaffUser.UniversityId,
                RoleLabel = pr.RoleLabel,
                PeriodYear = pr.PeriodYear,
                PeriodMonth = pr.PeriodMonth,
                CoursesAssignedCount = pr.CoursesAssignedCount,
                BaseSalary = pr.BaseSalary,
                TeachingAllowance = pr.TeachingAllowance,
                Deductions = pr.Deductions,
                NetPay = pr.NetPay,
                Status = pr.Status,
                ReferenceNumber = pr.ReferenceNumber,
                Notes = pr.Notes,
                PaidAtUtc = pr.PaidAtUtc
            })
            .ToListAsync();

        var facultyOptions = await GetStaffSelectListAsync();

        return new AdminPayrollViewModel
        {
            PeriodYear = year,
            PeriodMonth = periodMonth,
            SelectedStatus = status,
            Search = search?.Trim(),
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            FilteredTotalCount = filteredCount,
            TotalNetPayroll = stats?.TotalNet ?? 0m,
            TotalPaidPayroll = stats?.TotalPaid ?? 0m,
            PendingRecordsCount = stats?.PendingCount ?? 0,
            PaidRecordsCount = stats?.PaidCount ?? 0,
            StaffOptions = facultyOptions,
            Items = items
        };
    }

    public async Task<AdminOperationResult> CreatePayrollRecordAsync(CreatePayrollInputModel input, string? adminUserId)
    {
        if (input == null || string.IsNullOrWhiteSpace(input.StaffUserId) || input.PeriodYear < 2020 || input.PeriodMonth < 1 || input.PeriodMonth > 12)
        {
            return new AdminOperationResult(false, "Valid staff member, year, and month are required.");
        }

        if (input.BaseSalary < 0 || input.TeachingAllowance < 0 || input.Deductions < 0)
        {
            return new AdminOperationResult(false, "Salary, allowance, and deductions cannot be negative.");
        }

        if (await _context.PayrollRecords.AnyAsync(pr => pr.StaffUserId == input.StaffUserId && pr.PeriodYear == input.PeriodYear && pr.PeriodMonth == input.PeriodMonth))
        {
            return new AdminOperationResult(false, $"A payroll record already exists for this staff member for {input.PeriodYear}-{input.PeriodMonth:D2}.");
        }

        var staffInfo = await GetStaffRoleAndCourseCountAsync(input.StaffUserId);
        if (staffInfo == null)
        {
            return new AdminOperationResult(false, "Selected staff user not found.");
        }

        decimal netPay = Math.Max(0m, decimal.Round(input.BaseSalary + input.TeachingAllowance - input.Deductions, 2));
        var entity = new PayrollRecord
        {
            StaffUserId = input.StaffUserId,
            RoleLabel = staffInfo.Value.RoleLabel,
            PeriodYear = input.PeriodYear,
            PeriodMonth = input.PeriodMonth,
            CoursesAssignedCount = staffInfo.Value.CoursesCount,
            BaseSalary = decimal.Round(input.BaseSalary, 2),
            TeachingAllowance = decimal.Round(input.TeachingAllowance, 2),
            Deductions = decimal.Round(input.Deductions, 2),
            NetPay = netPay,
            Status = PayrollStatus.Pending,
            Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim(),
            ProcessedById = adminUserId,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.PayrollRecords.Add(entity);
        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, "Payroll record created successfully.", entity.Id);
    }

    public async Task<AdminOperationResult> GenerateMonthlyPayrollAsync(
        int periodYear,
        int periodMonth,
        decimal teacherBaseSalary,
        decimal taBaseSalary,
        decimal perCourseAllowance,
        string? adminUserId)
    {
        if (periodYear < 2020 || periodYear > 2100 || periodMonth < 1 || periodMonth > 12)
        {
            return new AdminOperationResult(false, "Invalid payroll year or month.");
        }

        if (teacherBaseSalary < 0 || taBaseSalary < 0 || perCourseAllowance < 0)
        {
            return new AdminOperationResult(false, "Compensation amounts cannot be negative.");
        }

        var roleRows = await (from ur in _context.UserRoles.AsNoTracking()
                              join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                              join u in _context.Users.AsNoTracking() on ur.UserId equals u.Id
                              where u.IsActive && (r.Name == "Teacher" || r.Name == "Assistance")
                              select new
                              {
                                  u.Id,
                                  RoleName = r.Name!,
                                  TaughtCount = u.TaughtCourses.Count,
                                  AssistedCount = u.AssistedCourses.Count
                              })
                              .ToListAsync();

        if (!roleRows.Any())
        {
            return new AdminOperationResult(false, "No active faculty or teaching assistants found.");
        }

        var existingStaffIds = await _context.PayrollRecords
            .AsNoTracking()
            .Where(pr => pr.PeriodYear == periodYear && pr.PeriodMonth == periodMonth)
            .Select(pr => pr.StaffUserId)
            .ToHashSetAsync();

        int createdCount = 0;
        var now = DateTime.UtcNow;

        foreach (var group in roleRows.GroupBy(x => x.Id))
        {
            if (existingStaffIds.Contains(group.Key))
            {
                continue;
            }

            bool isTeacher = group.Any(x => x.RoleName == "Teacher");
            var first = group.First();
            int coursesCount = isTeacher ? first.TaughtCount : first.AssistedCount;
            decimal baseSal = isTeacher ? teacherBaseSalary : taBaseSalary;
            decimal allowance = decimal.Round(coursesCount * perCourseAllowance, 2);
            decimal net = decimal.Round(baseSal + allowance, 2);

            _context.PayrollRecords.Add(new PayrollRecord
            {
                StaffUserId = group.Key,
                RoleLabel = isTeacher ? "Teacher" : "Assistance",
                PeriodYear = periodYear,
                PeriodMonth = periodMonth,
                CoursesAssignedCount = coursesCount,
                BaseSalary = decimal.Round(baseSal, 2),
                TeachingAllowance = allowance,
                Deductions = 0m,
                NetPay = net,
                Status = PayrollStatus.Pending,
                ProcessedById = adminUserId,
                CreatedAtUtc = now
            });
            createdCount++;
        }

        if (createdCount == 0)
        {
            return new AdminOperationResult(false, $"Payroll records already exist for all active staff in {periodYear}-{periodMonth:D2}.");
        }

        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, $"Generated {createdCount} payroll record(s) for {periodYear}-{periodMonth:D2}.");
    }

    public async Task<AdminOperationResult> UpdatePayrollStatusAsync(
        int id,
        PayrollStatus status,
        string? referenceNumber,
        string? adminUserId)
    {
        var record = await _context.PayrollRecords.FindAsync(id);
        if (record == null)
        {
            return new AdminOperationResult(false, "Payroll record not found.");
        }

        record.Status = status;
        record.ProcessedById = adminUserId;
        if (status == PayrollStatus.Paid)
        {
            record.PaidAtUtc = DateTime.UtcNow;
            record.ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber)
                ? (record.ReferenceNumber ?? GenerateDocumentNumber("PRL"))
                : referenceNumber.Trim();
        }
        else if (status == PayrollStatus.Cancelled)
        {
            record.PaidAtUtc = null;
        }

        await _context.SaveChangesAsync();
        return new AdminOperationResult(true, $"Payroll record status updated to {status}.", record.Id);
    }

    // =========================================================================
    // SHARED HELPERS
    // =========================================================================

    private static string GenerateDocumentNumber(string prefix)
    {
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        return $"{prefix}-{stamp}-{suffix}";
    }

    private Task<List<SelectListItem>> GetSemesterSelectListAsync()
    {
        return _context.Semesters
            .AsNoTracking()
            .OrderByDescending(s => s.StartDate)
            .Select(s => new SelectListItem
            {
                Value = s.Id.ToString(),
                Text = $"{s.Name} ({s.Code})"
            })
            .ToListAsync();
    }

    private Task<List<SelectListItem>> GetUsersByRoleSelectListAsync(string roleName)
    {
        return (from ur in _context.UserRoles.AsNoTracking()
                join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                join u in _context.Users.AsNoTracking() on ur.UserId equals u.Id
                where r.Name == roleName && u.IsActive
                orderby u.FullName
                select new SelectListItem
                {
                    Value = u.Id,
                    Text = $"{u.FullName} ({(string.IsNullOrEmpty(u.UniversityId) ? u.Email : u.UniversityId)})"
                })
                .ToListAsync();
    }

    private Task<List<SelectListItem>> GetStaffSelectListAsync()
    {
        return (from ur in _context.UserRoles.AsNoTracking()
                join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                join u in _context.Users.AsNoTracking() on ur.UserId equals u.Id
                where u.IsActive && (r.Name == "Teacher" || r.Name == "Assistance")
                orderby u.FullName
                select new SelectListItem
                {
                    Value = u.Id,
                    Text = $"{u.FullName} [{r.Name}] ({(string.IsNullOrEmpty(u.UniversityId) ? u.Email : u.UniversityId)})"
                })
                .Distinct()
                .ToListAsync();
    }

    private async Task<(string RoleLabel, int CoursesCount)?> GetStaffRoleAndCourseCountAsync(string staffUserId)
    {
        var userStats = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == staffUserId)
            .Select(u => new
            {
                Taught = u.TaughtCourses.Count,
                Assisted = u.AssistedCourses.Count
            })
            .FirstOrDefaultAsync();

        if (userStats == null) return null;

        var roles = await (from ur in _context.UserRoles.AsNoTracking()
                           join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                           where ur.UserId == staffUserId
                           select r.Name)
                           .ToListAsync();

        bool isTeacher = roles.Contains("Teacher", StringComparer.OrdinalIgnoreCase);
        bool isAssistant = roles.Contains("Assistance", StringComparer.OrdinalIgnoreCase);
        string label = isTeacher ? "Teacher" : (isAssistant ? "Assistance" : "Staff");
        int count = isTeacher ? userStats.Taught : userStats.Assisted;

        return (label, count);
    }
}
