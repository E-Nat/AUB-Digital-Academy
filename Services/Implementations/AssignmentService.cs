using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;

namespace AUBDigitalAcademy.Services.Implementations;

public class AssignmentService : IAssignmentService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<AssignmentService> _logger;
    private readonly IStudentLearningService _studentLearningService;
    private readonly IAssignmentStorageService? _storageService;
    private readonly IHtmlSanitizationService _htmlSanitizer;

    public AssignmentService(
        ApplicationDbContext context,
        ILogger<AssignmentService> logger,
        IStudentLearningService? studentLearningService = null,
        IAssignmentStorageService? storageService = null,
        IHtmlSanitizationService? htmlSanitizer = null)
    {
        _context = context;
        _logger = logger;
        _htmlSanitizer = htmlSanitizer ?? new HtmlSanitizationService();
        _studentLearningService = studentLearningService ?? new StudentLearningService(context, NullLogger<StudentLearningService>.Instance, _htmlSanitizer);
        _storageService = storageService;
    }
    public async Task<CurriculumOperationResult> CreateAssignmentAsync(AssignmentCreateViewModel model)
    {
        if (model == null) return CurriculumOperationResult.ValidationError("Invalid assignment data.");
        if (string.IsNullOrWhiteSpace(model.Title)) return CurriculumOperationResult.ValidationError("Assignment title is required.");
        if (string.IsNullOrWhiteSpace(model.Instruction)) return CurriculumOperationResult.ValidationError("Instructions are required.");
        if (model.ChapterId <= 0) return CurriculumOperationResult.ValidationError("Valid Module ID is required.");

        var chapter = await _context.Chapters.Include(ch => ch.Course).FirstOrDefaultAsync(ch => ch.Id == model.ChapterId);
        if (chapter == null) return CurriculumOperationResult.NotFound("Module not found.");
        if (model.CourseId > 0 && chapter.CourseId != model.CourseId)
        {
            return CurriculumOperationResult.ValidationError("Module does not belong to the specified course.");
        }

        int position = model.Position ?? await CurriculumAuthoringService.ComputeNextItemPositionAsync(_context, model.ChapterId);

        var courseItem = new CourseItem
        {
            Title = model.Title.Trim(),
            Position = position,
            Type = ItemType.Assignment,
            ChapterId = model.ChapterId
        };
        _context.CourseItems.Add(courseItem);
        await _context.SaveChangesAsync();

        var assignment = new Assignment
        {
            CourseItemId = courseItem.Id,
            Instruction = model.Instruction.Trim(),
            MaxScore = model.MaxScore > 0 ? model.MaxScore : 100.0,
            DueDate = model.DueDate != default ? model.DueDate : DateTime.UtcNow.AddDays(7)
        };
        _context.Assignments.Add(assignment);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Assignment ID {AssignmentId} created under CourseItem ID {CourseItemId} in Chapter {ChapterId}.",
            assignment.Id, courseItem.Id, model.ChapterId);

        return CurriculumOperationResult.Ok("Assignment created successfully.", courseItem.Id);
    }

    public async Task<CurriculumOperationResult> UpdateAssignmentAsync(AssignmentEditViewModel model)
    {
        if (model == null) return CurriculumOperationResult.ValidationError("Invalid assignment edit data.");
        if (string.IsNullOrWhiteSpace(model.Title)) return CurriculumOperationResult.ValidationError("Assignment title is required.");
        if (string.IsNullOrWhiteSpace(model.Instruction)) return CurriculumOperationResult.ValidationError("Instructions are required.");
        if (model.CourseItemId <= 0) return CurriculumOperationResult.ValidationError("Valid CourseItem ID is required.");

        var courseItem = await _context.CourseItems
            .Include(ci => ci.Assignment)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => ci.Id == model.CourseItemId && ci.Type == ItemType.Assignment);

        if (courseItem == null || courseItem.Assignment == null) return CurriculumOperationResult.NotFound("Assignment not found.");

        if (model.CourseId > 0 && courseItem.Chapter.CourseId != model.CourseId)
        {
            return CurriculumOperationResult.ValidationError("Assignment does not belong to the specified course.");
        }
        if (model.ChapterId > 0 && courseItem.ChapterId != model.ChapterId)
        {
            return CurriculumOperationResult.ValidationError("Assignment does not belong to the specified module.");
        }

        courseItem.Title = model.Title.Trim();
        courseItem.Position = model.Position;
        courseItem.Assignment.Instruction = model.Instruction.Trim();
        courseItem.Assignment.MaxScore = model.MaxScore > 0 ? model.MaxScore : 100.0;
        courseItem.Assignment.DueDate = model.DueDate != default ? model.DueDate : courseItem.Assignment.DueDate;

        await _context.SaveChangesAsync();
        _logger.LogInformation("Assignment ID {AssignmentId} updated successfully.", courseItem.Assignment.Id);
        return CurriculumOperationResult.Ok("Assignment updated successfully.");
    }

    public async Task<CurriculumOperationResult> DeleteAssignmentAsync(int courseItemId, int? expectedChapterId = null, int? expectedCourseId = null)
    {
        if (courseItemId <= 0) return CurriculumOperationResult.ValidationError("Invalid assignment item ID.");

        var courseItem = await _context.CourseItems
            .Include(ci => ci.Assignment)
                .ThenInclude(a => a!.Submissions)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Assignment);

        if (courseItem == null) return CurriculumOperationResult.NotFound("Assignment not found.");

        if (expectedCourseId.HasValue && courseItem.Chapter.CourseId != expectedCourseId.Value)
        {
            return CurriculumOperationResult.ValidationError("Assignment does not belong to the specified course.");
        }
        if (expectedChapterId.HasValue && courseItem.ChapterId != expectedChapterId.Value)
        {
            return CurriculumOperationResult.ValidationError("Assignment does not belong to the specified module.");
        }

        if (courseItem.Assignment != null && courseItem.Assignment.Submissions.Any())
        {
            _logger.LogWarning("Safe delete blocked for Assignment ID {AssignmentId}: Student submissions exist.", courseItem.Assignment.Id);
            return CurriculumOperationResult.BlockedByStudentData(courseItemId, courseItem.Title, "Cannot delete assignment because student submissions already exist. Deletion is blocked to preserve student academic records.", 0, courseItem.Assignment.Submissions.Count);
        }

        _context.CourseItems.Remove(courseItem);
        await _context.SaveChangesAsync();
        _logger.LogInformation("Assignment CourseItem ID {CourseItemId} safely deleted.", courseItemId);
        return CurriculumOperationResult.Success(courseItemId, courseItem.Title, "Assignment deleted successfully.", courseItem.Chapter?.CourseId);
    }

    public async Task<AssignmentEditViewModel?> GetAssignmentByIdAsync(int courseItemId)
    {
        if (courseItemId <= 0) return null;

        var courseItem = await _context.CourseItems
            .AsNoTracking()
            .Include(ci => ci.Assignment)
            .Include(ci => ci.Chapter)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Assignment);

        if (courseItem == null || courseItem.Assignment == null) return null;

        return new AssignmentEditViewModel
        {
            CourseItemId = courseItem.Id,
            AssignmentId = courseItem.Assignment.Id,
            ChapterId = courseItem.ChapterId,
            CourseId = courseItem.Chapter.CourseId,
            Title = courseItem.Title,
            Instruction = courseItem.Assignment.Instruction,
            MaxScore = courseItem.Assignment.MaxScore,
            DueDate = courseItem.Assignment.DueDate,
            Position = courseItem.Position
        };
    }

    // =========================================================================
    // PHASE 4 — ASSIGNMENT STUDENT PLAYER & SUBMISSION
    // =========================================================================

    public async Task<StudentAssignmentViewModel?> GetStudentAssignmentAsync(int courseId, int courseItemId, string studentId, bool allowAdminPreview = false)
    {
        if (courseId <= 0 || courseItemId <= 0 || string.IsNullOrWhiteSpace(studentId)) return null;

        if (!allowAdminPreview)
        {
            var isEnrolled = await _context.Enrollments.AnyAsync(e => e.StudentId == studentId && e.CourseId == courseId);
            if (!isEnrolled)
            {
                _logger.LogWarning("GetStudentAssignmentAsync: Student {StudentId} is not enrolled in Course {CourseId}.", studentId, courseId);
                return null;
            }
        }

        var courseItem = await _context.CourseItems
            .AsNoTracking()
            .Include(ci => ci.Chapter)
                .ThenInclude(ch => ch.Course)
                    .ThenInclude(c => c!.Teacher)
            .Include(ci => ci.Assignment)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Assignment);

        if (courseItem == null || courseItem.Assignment == null || courseItem.Chapter == null)
        {
            _logger.LogWarning("GetStudentAssignmentAsync: Assignment CourseItem ID {CourseItemId} not found.", courseItemId);
            return null;
        }

        if (courseItem.Chapter.CourseId != courseId)
        {
            _logger.LogWarning("GetStudentAssignmentAsync: CourseItem {CourseItemId} does not belong to Course {CourseId}.", courseItemId, courseId);
            return null;
        }

        var assignment = courseItem.Assignment;
        var course = courseItem.Chapter.Course!;

        // Load student submission history for this assignment
        var submissions = await _context.AssignmentSubmissions
            .AsNoTracking()
            .Where(s => s.AssignmentId == assignment.Id && s.StudentId == studentId)
            .Include(s => s.GradedBy)
            .Include(s => s.Attachments.Where(a => !a.IsDeleted))
            .OrderByDescending(s => s.AttemptNumber)
            .ToListAsync();

        var latestSub = submissions.FirstOrDefault(s => s.IsLatest) ?? submissions.FirstOrDefault();

        var submissionHistory = submissions.Select(s => new StudentAssignmentAttemptViewModel
        {
            SubmissionId = s.Id,
            AttemptNumber = s.AttemptNumber,
            SubmittedAt = s.SubmittedAt,
            Status = s.Status,
            Score = s.Score,
            MaxScore = assignment.MaxScore,
            Feedback = s.Feedback,
            FileUrl = s.FileUrl,
            OriginalFileName = s.OriginalFileName,
            ExternalUrl = s.ExternalUrl,
            TextResponse = s.TextResponse,
            IsLatest = s.IsLatest,
            Attachments = s.Attachments.Where(a => !a.IsDeleted).Select(a => new StudentAttachmentViewModel
            {
                Id = a.Id,
                OriginalFileName = a.OriginalFileName,
                FileSizeBytes = a.FileSizeBytes,
                ContentType = a.ContentType,
                StoragePath = a.StoragePath,
                IsDeleted = a.IsDeleted
            }).ToList()
        }).OrderBy(s => s.AttemptNumber).ToList();

        var nav = await _studentLearningService.BuildStudentCurriculumNavigationAsync(courseId, studentId, courseItemId, courseItem.ChapterId, allowAdminPreview);
        var (isAssignmentAccessible, missingAssignmentPrereqs) = await _studentLearningService.CheckItemAccessAsync(courseItem.Id, studentId, allowAdminPreview);

        return new StudentAssignmentViewModel
        {
            CourseId = course.Id,
            CourseCode = course.Code,
            CourseTitle = course.Title,
            TeacherName = course.Teacher?.FullName ?? course.Teacher?.UserName,
            ModuleId = courseItem.Chapter.Id,
            ModuleTitle = courseItem.Chapter.Title,
            ModulePosition = courseItem.Chapter.Position,
            CourseItemId = courseItem.Id,
            AssignmentId = assignment.Id,
            Title = courseItem.Title,
            Position = courseItem.Position,
            Instruction = assignment.Instruction,
            DueDate = assignment.DueDate,
            MaxScore = assignment.MaxScore,
            IsLocked = !isAssignmentAccessible,
            MissingPrerequisites = missingAssignmentPrereqs,
            HasSubmission = latestSub != null,
            LatestSubmissionId = latestSub?.Id,
            LatestAttemptNumber = latestSub?.AttemptNumber ?? 0,
            LatestStatus = latestSub?.Status,
            LatestScore = latestSub?.Score,
            LatestFeedback = latestSub?.Feedback,
            LatestSubmittedAt = latestSub?.SubmittedAt,
            LatestGradedAt = latestSub?.GradedAt,
            LatestGradedByName = latestSub?.GradedBy?.FullName ?? latestSub?.GradedBy?.UserName,
            LatestFileUrl = latestSub?.FileUrl,
            LatestOriginalFileName = latestSub?.OriginalFileName,
            LatestExternalUrl = latestSub?.ExternalUrl,
            LatestTextResponse = latestSub?.TextResponse,
            LatestAttachments = latestSub?.Attachments.Where(a => !a.IsDeleted).Select(a => new StudentAttachmentViewModel
            {
                Id = a.Id,
                OriginalFileName = a.OriginalFileName,
                FileSizeBytes = a.FileSizeBytes,
                ContentType = a.ContentType,
                StoragePath = a.StoragePath,
                IsDeleted = a.IsDeleted
            }).ToList() ?? new(),
            SubmissionHistory = submissionHistory,
            Modules = nav.Modules,
            CourseProgressPercentage = nav.ProgressPercentage,
            CompletedLessonsCount = nav.CompletedLessonsCount,
            TotalLessonsCount = nav.TotalLessonsCount
        };
    }

    public async Task<(CurriculumOperationResult Result, AssignmentSubmission? Submission)> SubmitAssignmentAsync(
        int courseId,
        int courseItemId,
        string studentId,
        Microsoft.AspNetCore.Http.IFormFile? file,
        string? externalUrl,
        string? textResponse,
        IEnumerable<Microsoft.AspNetCore.Http.IFormFile>? files = null)
    {
        if (courseId <= 0 || courseItemId <= 0 || string.IsNullOrWhiteSpace(studentId))
        {
            return (CurriculumOperationResult.ValidationError("Invalid course, item, or student information."), null);
        }

        var isEnrolled = await _context.Enrollments.AnyAsync(e => e.StudentId == studentId && e.CourseId == courseId);
        if (!isEnrolled)
        {
            return (CurriculumOperationResult.Forbidden("Student is not enrolled in this course."), null);
        }

        var courseItem = await _context.CourseItems
            .Include(ci => ci.Chapter)
            .Include(ci => ci.Assignment)
            .FirstOrDefaultAsync(ci => ci.Id == courseItemId && ci.Type == ItemType.Assignment);

        if (courseItem == null || courseItem.Assignment == null || courseItem.Chapter == null)
        {
            return (CurriculumOperationResult.NotFound("Assignment not found."), null);
        }

        if (courseItem.Chapter.CourseId != courseId)
        {
            return (CurriculumOperationResult.ValidationError("Assignment does not belong to the specified course."), null);
        }

        var assignment = courseItem.Assignment;

        // Combine files
        var uploadFiles = new List<Microsoft.AspNetCore.Http.IFormFile>();
        if (files != null)
        {
            uploadFiles.AddRange(files.Where(f => f != null && f.Length > 0));
        }
        if (file != null && file.Length > 0 && !uploadFiles.Contains(file))
        {
            uploadFiles.Insert(0, file);
        }

        if (uploadFiles.Count > 5)
        {
            return (CurriculumOperationResult.ValidationError("You can upload a maximum of 5 files per submission."), null);
        }

        // Validate External URL
        string? validExternalUrl = null;
        if (!string.IsNullOrWhiteSpace(externalUrl))
        {
            validExternalUrl = _htmlSanitizer.SanitizeHttpUrl(externalUrl);
            if (validExternalUrl == null)
            {
                return (CurriculumOperationResult.ValidationError("Invalid URL protocol. Only HTTP and HTTPS URLs are permitted."), null);
            }
        }

        bool hasFiles = uploadFiles.Any();
        bool hasUrl = !string.IsNullOrWhiteSpace(validExternalUrl);
        bool hasText = !string.IsNullOrWhiteSpace(textResponse);

        if (!hasFiles && !hasUrl && !hasText)
        {
            return (CurriculumOperationResult.ValidationError("Please provide a file upload, external URL, or written text response."), null);
        }

        var createdAttachments = new List<AssignmentAttachment>();
        var newlySavedPaths = new List<string>();
        string? firstSavedPath = null;
        string? firstOriginalName = null;
        long? firstFileSizeBytes = null;
        string? firstContentType = null;

        async Task CleanupSavedFilesAsync()
        {
            if (_storageService == null || newlySavedPaths.Count == 0) return;

            foreach (var storedPath in newlySavedPaths)
            {
                try
                {
                    var deleted = await _storageService.DeleteAssignmentFileAsync(storedPath);
                    if (!deleted)
                    {
                        _logger.LogWarning("SubmitAssignmentAsync cleanup: File '{StoredPath}' was not deleted or already absent.", storedPath);
                    }
                }
                catch (Exception cleanupEx)
                {
                    _logger.LogError(cleanupEx, "SubmitAssignmentAsync cleanup failed for '{StoredPath}'.", storedPath);
                }
            }
        }

        if (hasFiles)
        {
            if (_storageService == null)
            {
                return (CurriculumOperationResult.Failed("File storage service is not configured."), null);
            }

            foreach (var f in uploadFiles)
            {
                if (f.Length > 10 * 1024 * 1024)
                {
                    await CleanupSavedFilesAsync();
                    return (CurriculumOperationResult.ValidationError($"File '{f.FileName}' exceeds the maximum allowed size of 10 MB."), null);
                }

                var saveResult = await _storageService.SaveAssignmentFileAsync(f, studentId, assignment.Id);
                if (!saveResult.Success)
                {
                    await CleanupSavedFilesAsync();
                    return (CurriculumOperationResult.ValidationError(saveResult.ErrorMessage ?? $"File upload failed for '{f.FileName}'."), null);
                }

                if (!string.IsNullOrWhiteSpace(saveResult.StoredPath))
                {
                    newlySavedPaths.Add(saveResult.StoredPath);
                }

                if (firstSavedPath == null)
                {
                    firstSavedPath = saveResult.StoredPath;
                    firstOriginalName = saveResult.OriginalName;
                    firstFileSizeBytes = saveResult.FileSize;
                    firstContentType = saveResult.ContentType;
                }

                createdAttachments.Add(new AssignmentAttachment
                {
                    StoragePath = saveResult.StoredPath ?? string.Empty,
                    OriginalFileName = saveResult.OriginalName ?? f.FileName,
                    FileSizeBytes = saveResult.FileSize ?? f.Length,
                    ContentType = saveResult.ContentType ?? "application/octet-stream",
                    UploadedAt = DateTime.UtcNow,
                    IsDeleted = false
                });
            }
        }

        // Determine status (Late vs Submitted - late allowed with zero penalties)
        var now = DateTime.UtcNow;
        var status = now > assignment.DueDate ? SubmissionStatus.Late : SubmissionStatus.Submitted;

        // Count prior attempts to set AttemptNumber
        var priorSubmissions = await _context.AssignmentSubmissions
            .Where(s => s.AssignmentId == assignment.Id && s.StudentId == studentId)
            .ToListAsync();

        int nextAttemptNumber = priorSubmissions.Count + 1;

        // Mark previous submissions as not latest
        foreach (var prev in priorSubmissions)
        {
            prev.IsLatest = false;
        }

        var newSubmission = new AssignmentSubmission
        {
            AssignmentId = assignment.Id,
            StudentId = studentId,
            AttemptNumber = nextAttemptNumber,
            IsLatest = true,
            FileUrl = firstSavedPath ?? validExternalUrl,
            OriginalFileName = firstOriginalName,
            FileSizeBytes = firstFileSizeBytes,
            ContentType = firstContentType,
            ExternalUrl = validExternalUrl,
            TextResponse = hasText ? textResponse!.Trim() : null,
            SubmittedAt = now,
            Status = status,
            Attachments = createdAttachments
        };

        try
        {
            _context.AssignmentSubmissions.Add(newSubmission);
            await _context.SaveChangesAsync();
        }
        catch
        {
            await CleanupSavedFilesAsync();
            throw;
        }

        _logger.LogInformation("Student {StudentId} submitted Assignment {AssignmentId} (Attempt {Attempt}, Status {Status}, Attachments {Count}, ExternalUrl {HasUrl}).",
            studentId, assignment.Id, nextAttemptNumber, status, createdAttachments.Count, hasUrl);

        return (CurriculumOperationResult.Ok($"Assignment submitted successfully! (Attempt #{nextAttemptNumber}{(status == SubmissionStatus.Late ? " - Submitted Late" : "")})", newSubmission.Id), newSubmission);
    }

}
