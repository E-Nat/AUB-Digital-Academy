using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;

namespace AUBDigitalAcademy.Controllers;

[Authorize(Roles = "Admin,Teacher")]
public class AcademicController : Controller
{
    private readonly ICourseService _courseService;
    private readonly IAcademicLookupService _academicLookupService;
    private readonly UserManager<User> _userManager;
    private readonly ILogger<AcademicController> _logger;
    private readonly ICurriculumService _curriculumService;
    private readonly IHtmlSanitizationService _htmlSanitizer;
    private readonly IVideoStorageService? _videoStorageService;
    private readonly IBookStorageService? _bookStorageService;

    [Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
    public AcademicController(
        ICourseService courseService,
        IAcademicLookupService academicLookupService,
        UserManager<User> userManager,
        ILogger<AcademicController> logger,
        ICurriculumService curriculumService,
        IHtmlSanitizationService? htmlSanitizer = null,
        IVideoStorageService? videoStorageService = null,
        IBookStorageService? bookStorageService = null)
    {
        _courseService = courseService;
        _academicLookupService = academicLookupService;
        _userManager = userManager;
        _logger = logger;
        _htmlSanitizer = htmlSanitizer ?? new AUBDigitalAcademy.Services.Implementations.HtmlSanitizationService();
        _curriculumService = curriculumService;
        _videoStorageService = videoStorageService;
        _bookStorageService = bookStorageService;
    }

    public AcademicController(
        ICourseService courseService,
        ApplicationDbContext context,
        UserManager<User> userManager,
        ILogger<AcademicController> logger,
        ICurriculumService? curriculumService = null,
        IHtmlSanitizationService? htmlSanitizer = null,
        IVideoStorageService? videoStorageService = null,
        IBookStorageService? bookStorageService = null,
        IAcademicLookupService? academicLookupService = null)
    {
        _courseService = courseService;
        _academicLookupService = academicLookupService ?? new AUBDigitalAcademy.Services.Implementations.AcademicLookupService(context, NullLogger<AUBDigitalAcademy.Services.Implementations.AcademicLookupService>.Instance);
        _userManager = userManager;
        _logger = logger;
        _htmlSanitizer = htmlSanitizer ?? new AUBDigitalAcademy.Services.Implementations.HtmlSanitizationService();
        _curriculumService = curriculumService ?? new AUBDigitalAcademy.Services.Implementations.CurriculumService(context, NullLogger<AUBDigitalAcademy.Services.Implementations.CurriculumService>.Instance, null, _htmlSanitizer);
        _videoStorageService = videoStorageService;
        _bookStorageService = bookStorageService;
    }

    private string? GetCurrentUserId()
    {
        return _userManager?.GetUserId(User)
               ?? User?.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    private bool IsAjaxRequest()
    {
        return Request != null &&
               string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.Ordinal);
    }

    private IActionResult ForbiddenResult(bool forceJson = false)
    {
        if (forceJson || IsAjaxRequest())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                success = false,
                message = "You do not have permission to manage this course."
            });
        }
        return Forbid();
    }

    private async Task<bool> CanManageCourseAsync(int? courseId)
    {
        if (User?.IsInRole("Admin") == true)
        {
            return true;
        }

        if (!courseId.HasValue || courseId.Value <= 0)
        {
            return false;
        }

        var currentUserId = GetCurrentUserId();
        if (string.IsNullOrWhiteSpace(currentUserId))
        {
            return false;
        }

        return await _academicLookupService.IsCourseTeacherAsync(courseId.Value, currentUserId);
    }

    private Task<int?> ResolveCourseIdFromChapterAsync(int chapterId)
        => _academicLookupService.ResolveCourseIdFromChapterAsync(chapterId);

    private Task<int?> ResolveCourseIdFromCourseItemAsync(int id, ItemType? expectedType = null, bool alsoCheckLessonId = false)
        => _academicLookupService.ResolveCourseIdFromCourseItemAsync(id, expectedType, alsoCheckLessonId);

    private Task<int?> ResolveCourseIdFromQuizAsync(int quizOrItemId, bool allowCourseItemId = false)
        => _academicLookupService.ResolveCourseIdFromQuizAsync(quizOrItemId, allowCourseItemId);

    private Task<int?> ResolveCourseIdFromQuestionAsync(int questionId)
        => _academicLookupService.ResolveCourseIdFromQuestionAsync(questionId);

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> Course(
        int page = 1,
        int pageSize = 20,
        string? status = null,
        string? search = null,
        int? categoryId = null)
    {
        ViewData["Title"] = "Course Management";
        ViewData["ActivePage"] = "Courses";

        var viewModel = await BuildCourseManagementViewModelAsync(
            status: status,
            search: search,
            categoryId: categoryId,
            page: page,
            pageSize: pageSize);
        return View(viewModel);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> CreateCourse()
    {
        ViewData["Title"] = "Add New Course";
        ViewData["ActivePage"] = "Courses";

        var model = new CourseCreateViewModel();
        await PopulateDropdownsAsync(model);
        return View(model);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCourse(CourseCreateViewModel createModel, string? submitAction = null)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        // Determine status based on action button clicked (Save Draft vs Publish)
        bool isPublish = submitAction?.Split(',', StringSplitOptions.TrimEntries).Any(s => string.Equals(s, "publish", StringComparison.OrdinalIgnoreCase)) == true;
        bool isDraft = submitAction?.Split(',', StringSplitOptions.TrimEntries).Any(s => string.Equals(s, "draft", StringComparison.OrdinalIgnoreCase)) == true;

        if (isDraft)
        {
            createModel.Status = CourseStatus.Draft;
        }
        else if (isPublish)
        {
            createModel.Status = CourseStatus.Published;
        }

        // Validate duplicate course code
        if (!string.IsNullOrWhiteSpace(createModel.Code) && await _courseService.CourseCodeExistsAsync(createModel.Code))
        {
            ModelState.AddModelError("CreateModel.Code", "A course with this course code already exists.");
            ModelState.AddModelError(nameof(createModel.Code), "A course with this course code already exists.");
        }

        await ValidateCourseReferenceOptionsAsync(
            prefix: "CreateModel",
            teacherId: createModel.TeacherId,
            majorId: createModel.MajorId,
            semesterId: createModel.SemesterId,
            categoryId: createModel.CategoryId);

        // Validate Thumbnail URL/path if provided
        if (!string.IsNullOrWhiteSpace(createModel.Thumbnail) && !_htmlSanitizer.IsSafeResourceUrl(createModel.Thumbnail))
        {
            const string thumbErr = "Invalid cover image URL or path. Only http://, https://, or safe relative paths are permitted.";
            ModelState.AddModelError("CreateModel.Thumbnail", thumbErr);
            ModelState.AddModelError(nameof(createModel.Thumbnail), thumbErr);
        }

        if (!ModelState.IsValid)
        {
            if (isAjax)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                return Json(new { success = false, message = "Please correct the errors in the form.", errors });
            }

            var vm = await BuildCourseManagementViewModelAsync(existingCreateModel: createModel);
            ViewData["Title"] = "Course Management";
            ViewData["ActivePage"] = "Courses";
            ViewBag.OpenCreateModal = true;
            return View("Course", vm);
        }

        try
        {
            var course = new Course
            {
                Code = createModel.Code.Trim().ToUpper(),
                Title = createModel.Title.Trim(),
                Description = createModel.Description?.Trim(),
                Thumbnail = string.IsNullOrWhiteSpace(createModel.Thumbnail) ? null : createModel.Thumbnail.Trim(),
                Status = createModel.Status,
                MajorId = createModel.MajorId,
                SemesterId = createModel.SemesterId,
                TeacherId = createModel.TeacherId
            };

            var createdCourse = await _courseService.CreateCourseAsync(course);

            var successMessage = createdCourse.Status == CourseStatus.Published
                ? "Course published successfully."
                : "Course saved as draft successfully.";

            TempData["SuccessMessage"] = successMessage;

            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = successMessage,
                    courseId = createdCourse.Id,
                    isPublished = createdCourse.Status == CourseStatus.Published,
                    redirectUrl = Url.Action("Course", "Academic")
                });
            }

            return RedirectToAction(nameof(Course));
        }
        catch (InvalidOperationException ex)
        {
            if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError("CreateModel.Code", "A course with this course code already exists.");
                ModelState.AddModelError(nameof(createModel.Code), "A course with this course code already exists.");
            }
            ModelState.AddModelError(string.Empty, ex.Message);
            if (isAjax)
            {
                return Json(new { success = false, message = ex.Message });
            }

            var vm = await BuildCourseManagementViewModelAsync(existingCreateModel: createModel);
            ViewBag.OpenCreateModal = true;
            return View("Course", vm);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create course {Code}", createModel.Code);
            var errorMsg = "An unexpected error occurred while saving the course. Please try again.";

            if (isAjax)
            {
                return Json(new { success = false, message = errorMsg });
            }

            ModelState.AddModelError(string.Empty, errorMsg);
            var vm = await BuildCourseManagementViewModelAsync(existingCreateModel: createModel);
            ViewBag.OpenCreateModal = true;
            return View("Course", vm);
        }
    }

    [HttpGet]
    public async Task<IActionResult> GetCourseJson(int id)
    {
        if (id <= 0)
        {
            return BadRequest(new { success = false, message = "Invalid course ID." });
        }

        var course = await _courseService.GetCourseByIdAsync(id);
        if (course == null)
        {
            return NotFound(new { success = false, message = "Course not found." });
        }

        if (!await CanManageCourseAsync(course.Id))
        {
            return ForbiddenResult(forceJson: true);
        }

        return Json(new
        {
            success = true,
            course = new
            {
                id = course.Id,
                title = course.Title,
                code = course.Code,
                description = course.Description ?? "",
                thumbnail = course.Thumbnail ?? "",
                status = (int)course.Status,
                statusName = course.Status.ToString(),
                majorId = course.MajorId,
                semesterId = course.SemesterId,
                teacherId = course.TeacherId,
                categoryId = course.Major?.CategoryId ?? 0
            }
        });
    }

    [HttpGet]
    public async Task<IActionResult> EditCourse(int id)
    {
        ViewData["Title"] = "Edit Course";
        ViewData["ActivePage"] = "Courses";

        if (id <= 0)
        {
            TempData["ErrorMessage"] = "Invalid course ID.";
            return RedirectToAction(nameof(Course));
        }

        var course = await _courseService.GetCourseByIdAsync(id);
        if (course == null)
        {
            TempData["ErrorMessage"] = "Course not found.";
            return RedirectToAction(nameof(Course));
        }

        if (!await CanManageCourseAsync(course.Id))
        {
            return Forbid();
        }

        var editModel = new CourseEditViewModel
        {
            Id = course.Id,
            Title = course.Title,
            Code = course.Code,
            Description = course.Description,
            Thumbnail = course.Thumbnail,
            Status = course.Status,
            MajorId = course.MajorId,
            SemesterId = course.SemesterId,
            TeacherId = course.TeacherId,
            CategoryId = course.Major?.CategoryId
        };

        var vm = await BuildCourseManagementViewModelAsync(existingEditModel: editModel);
        ViewBag.OpenEditModal = true;
        return View("Course", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditCourse(CourseEditViewModel editModel, string? submitAction = null)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        if (editModel.Id <= 0)
        {
            ModelState.AddModelError(string.Empty, "Invalid course ID.");
        }
        else
        {
            var existingTeacherId = await _academicLookupService.GetCourseTeacherIdAsync(editModel.Id);
            if (existingTeacherId != null)
            {
                if (!await CanManageCourseAsync(editModel.Id))
                {
                    return ForbiddenResult();
                }

                // Teachers cannot reassign course ownership to another instructor
                if (!User.IsInRole("Admin"))
                {
                    editModel.TeacherId = existingTeacherId;
                }
            }
        }

        // Determine status based on button clicked if specified
        bool isPublish = submitAction?.Split(',', StringSplitOptions.TrimEntries).Any(s => string.Equals(s, "publish", StringComparison.OrdinalIgnoreCase)) == true;
        bool isDraft = submitAction?.Split(',', StringSplitOptions.TrimEntries).Any(s => string.Equals(s, "draft", StringComparison.OrdinalIgnoreCase)) == true;

        if (isDraft)
        {
            editModel.Status = CourseStatus.Draft;
        }
        else if (isPublish)
        {
            editModel.Status = CourseStatus.Published;
        }

        // Validate duplicate course code (excluding current course ID)
        if (!string.IsNullOrWhiteSpace(editModel.Code) && await _courseService.CourseCodeExistsAsync(editModel.Code, editModel.Id))
        {
            ModelState.AddModelError("EditModel.Code", "A course with this course code already exists.");
            ModelState.AddModelError(nameof(editModel.Code), "A course with this course code already exists.");
        }

        await ValidateCourseReferenceOptionsAsync(
            prefix: "EditModel",
            teacherId: editModel.TeacherId,
            majorId: editModel.MajorId,
            semesterId: editModel.SemesterId,
            categoryId: editModel.CategoryId);

        // Validate Thumbnail URL/path if provided
        if (!string.IsNullOrWhiteSpace(editModel.Thumbnail) && !_htmlSanitizer.IsSafeResourceUrl(editModel.Thumbnail))
        {
            const string thumbErr = "Invalid cover image URL or path. Only http://, https://, or safe relative paths are permitted.";
            ModelState.AddModelError("EditModel.Thumbnail", thumbErr);
            ModelState.AddModelError(nameof(editModel.Thumbnail), thumbErr);
        }

        if (!ModelState.IsValid)
        {
            if (isAjax)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                return Json(new { success = false, message = "Please correct the errors in the form.", errors });
            }

            var vm = await BuildCourseManagementViewModelAsync(existingEditModel: editModel);
            ViewData["Title"] = "Course Management";
            ViewData["ActivePage"] = "Courses";
            ViewBag.OpenEditModal = true;
            return View("Course", vm);
        }

        try
        {
            var course = new Course
            {
                Id = editModel.Id,
                Code = editModel.Code.Trim().ToUpper(),
                Title = editModel.Title.Trim(),
                Description = editModel.Description?.Trim(),
                Thumbnail = string.IsNullOrWhiteSpace(editModel.Thumbnail) ? null : editModel.Thumbnail.Trim(),
                Status = editModel.Status,
                MajorId = editModel.MajorId,
                SemesterId = editModel.SemesterId,
                TeacherId = editModel.TeacherId
            };

            var updated = await _courseService.UpdateCourseAsync(course);
            if (!updated)
            {
                var notFoundMsg = "The course could not be found to update.";
                if (isAjax) return Json(new { success = false, message = notFoundMsg });
                TempData["ErrorMessage"] = notFoundMsg;
                return RedirectToAction(nameof(Course));
            }

            var successMessage = "Course updated successfully.";

            TempData["SuccessMessage"] = successMessage;

            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = successMessage,
                    courseId = course.Id,
                    redirectUrl = Url.Action("Course", "Academic")
                });
            }

            return RedirectToAction(nameof(Course));
        }
        catch (InvalidOperationException ex)
        {
            if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError("EditModel.Code", "A course with this course code already exists.");
                ModelState.AddModelError(nameof(editModel.Code), "A course with this course code already exists.");
            }
            ModelState.AddModelError(string.Empty, ex.Message);
            if (isAjax)
            {
                return Json(new { success = false, message = ex.Message });
            }

            var vm = await BuildCourseManagementViewModelAsync(existingEditModel: editModel);
            ViewBag.OpenEditModal = true;
            return View("Course", vm);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update course ID {Id} ({Code})", editModel.Id, editModel.Code);
            var errorMsg = "An unexpected error occurred while updating the course. Please try again.";

            if (isAjax)
            {
                return Json(new { success = false, message = errorMsg });
            }

            ModelState.AddModelError(string.Empty, errorMsg);
            var vm = await BuildCourseManagementViewModelAsync(existingEditModel: editModel);
            ViewBag.OpenEditModal = true;
            return View("Course", vm);
        }
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteCourse(int id)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        if (id <= 0)
        {
            var invalidMsg = "Invalid course ID.";
            if (isAjax)
            {
                return BadRequest(new { success = false, message = invalidMsg });
            }
            TempData["ErrorMessage"] = invalidMsg;
            return RedirectToAction(nameof(Course));
        }

        try
        {
            var result = await _courseService.DeleteCourseAsync(id);

            switch (result.Status)
            {
                case CourseDeleteStatus.Success:
                    var successMsg = string.IsNullOrWhiteSpace(result.Message)
                        ? "Course deleted successfully."
                        : result.Message;

                    TempData["SuccessMessage"] = successMsg;

                    if (isAjax)
                    {
                        return Json(new
                        {
                            success = true,
                            message = successMsg,
                            courseId = id,
                            redirectUrl = Url?.Action("Course", "Academic") ?? "/Academic/Course"
                        });
                    }

                    return RedirectToAction(nameof(Course));

                case CourseDeleteStatus.NotFound:
                    if (isAjax)
                    {
                        return NotFound(new { success = false, message = result.Message });
                    }

                    TempData["ErrorMessage"] = result.Message;
                    return RedirectToAction(nameof(Course));

                case CourseDeleteStatus.BlockedByStudentData:
                    if (isAjax)
                    {
                        return Json(new
                        {
                            success = false,
                            blocked = true,
                            message = result.Message,
                            courseId = id,
                            enrollments = result.EnrollmentCount,
                            progress = result.ProgressCount,
                            quizSubmissions = result.QuizSubmissionCount,
                            assignmentSubmissions = result.AssignmentSubmissionCount
                        });
                    }

                    TempData["ErrorMessage"] = result.Message;
                    return RedirectToAction(nameof(Course));

                case CourseDeleteStatus.Failed:
                default:
                    if (isAjax)
                    {
                        return Json(new { success = false, message = result.Message });
                    }

                    TempData["ErrorMessage"] = result.Message;
                    return RedirectToAction(nameof(Course));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error deleting course ID {CourseId}", id);
            var errorMsg = "An unexpected error occurred while deleting the course. Please try again.";

            if (isAjax)
            {
                return Json(new { success = false, message = errorMsg });
            }

            TempData["ErrorMessage"] = errorMsg;
            return RedirectToAction(nameof(Course));
        }
    }

    // ==========================================
    // MODULE (CHAPTER) MANAGEMENT ACTIONS
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> Curriculum(int id)
    {
        if (id <= 0)
        {
            TempData["ErrorMessage"] = "Invalid course ID.";
            return RedirectToAction(nameof(Course));
        }

        if (_curriculumService == null)
        {
            TempData["ErrorMessage"] = "Curriculum service is currently unavailable.";
            return RedirectToAction(nameof(Course));
        }

        var viewModel = await _curriculumService.GetCurriculumAsync(id);
        if (viewModel == null)
        {
            TempData["ErrorMessage"] = "Course not found.";
            return RedirectToAction(nameof(Course));
        }

        if (!await CanManageCourseAsync(id))
        {
            return Forbid();
        }

        ViewData["Title"] = $"{viewModel.CourseTitle} - Curriculum";
        ViewData["ActivePage"] = "Courses";

        return View("Curriculum", viewModel);
    }

    [HttpGet]
    public async Task<IActionResult> Chapter(int id) => await Curriculum(id);

    [HttpGet]
    public async Task<IActionResult> GetCourseModulesJson(int courseId)
    {
        if (courseId <= 0)
        {
            return BadRequest(new { success = false, message = "Invalid course ID." });
        }

        if (_curriculumService == null)
        {
            return StatusCode(500, new { success = false, message = "Curriculum service is unavailable." });
        }

        if (!await CanManageCourseAsync(courseId))
        {
            return ForbiddenResult(forceJson: true);
        }

        var modules = await _curriculumService.GetModulesByCourseIdAsync(courseId);
        return Json(new { success = true, courseId, modules });
    }

    [HttpGet]
    public async Task<IActionResult> GetModuleJson(int id)
    {
        if (id <= 0)
        {
            return BadRequest(new { success = false, message = "Invalid module ID." });
        }

        if (_curriculumService == null)
        {
            return StatusCode(500, new { success = false, message = "Curriculum service is unavailable." });
        }

        var chapter = await _curriculumService.GetChapterByIdAsync(id);
        if (chapter == null)
        {
            return NotFound(new { success = false, message = "Module not found." });
        }

        if (!await CanManageCourseAsync(chapter.CourseId))
        {
            return ForbiddenResult(forceJson: true);
        }

        return Json(new
        {
            success = true,
            module = new
            {
                id = chapter.Id,
                courseId = chapter.CourseId,
                title = chapter.Title,
                position = chapter.Position
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateModule(ModuleCreateViewModel model)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            if (isAjax)
            {
                return Json(new { success = false, message = "Please provide valid module information.", errors });
            }
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid module data.";
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (_curriculumService == null)
        {
            var serviceErr = "Curriculum service is unavailable.";
            if (isAjax) return Json(new { success = false, message = serviceErr });
            TempData["ErrorMessage"] = serviceErr;
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (model.CourseId > 0 && !await CanManageCourseAsync(model.CourseId))
        {
            return ForbiddenResult();
        }

        var result = await _curriculumService.CreateChapterAsync(model);

        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    moduleId = result.EntityId,
                    moduleTitle = result.EntityTitle,
                    courseId = model.CourseId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = model.CourseId })
                });
            }
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (isAjax)
        {
            return Json(new { success = false, message = result.Message, errors = result.Errors });
        }

        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditModule(ModuleEditViewModel model)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            if (isAjax)
            {
                return Json(new { success = false, message = "Please provide valid module information.", errors });
            }
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid module data.";
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (_curriculumService == null)
        {
            var serviceErr = "Curriculum service is unavailable.";
            if (isAjax) return Json(new { success = false, message = serviceErr });
            TempData["ErrorMessage"] = serviceErr;
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        var resolvedCourseId = await ResolveCourseIdFromChapterAsync(model.Id);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var result = await _curriculumService.UpdateChapterAsync(model);

        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    moduleId = result.EntityId,
                    moduleTitle = result.EntityTitle,
                    courseId = model.CourseId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = model.CourseId })
                });
            }
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (isAjax)
        {
            return Json(new { success = false, message = result.Message, errors = result.Errors });
        }

        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteModule(int id, int courseId)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        if (id <= 0)
        {
            var invalidMsg = "Invalid module ID.";
            if (isAjax) return BadRequest(new { success = false, message = invalidMsg });
            TempData["ErrorMessage"] = invalidMsg;
            return RedirectToAction(nameof(Curriculum), new { id = courseId });
        }

        if (_curriculumService == null)
        {
            var serviceErr = "Curriculum service is unavailable.";
            if (isAjax) return Json(new { success = false, message = serviceErr });
            TempData["ErrorMessage"] = serviceErr;
            return RedirectToAction(nameof(Curriculum), new { id = courseId });
        }

        var resolvedCourseId = await ResolveCourseIdFromChapterAsync(id);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var result = await _curriculumService.DeleteChapterAsync(id, courseId > 0 ? courseId : null);

        switch (result.Status)
        {
            case CurriculumOperationStatus.Success:
                TempData["SuccessMessage"] = result.Message;
                if (isAjax)
                {
                    return Json(new
                    {
                        success = true,
                        message = result.Message,
                        moduleId = id,
                        courseId = courseId,
                        redirectUrl = Url.Action(nameof(Curriculum), new { id = courseId })
                    });
                }
                return RedirectToAction(nameof(Curriculum), new { id = courseId });

            case CurriculumOperationStatus.BlockedByStudentData:
                if (isAjax)
                {
                    return Json(new
                    {
                        success = false,
                        blocked = true,
                        message = result.Message,
                        moduleId = id,
                        progressCount = result.ProgressCount,
                        submissionCount = result.SubmissionCount
                    });
                }
                TempData["ErrorMessage"] = result.Message;
                return RedirectToAction(nameof(Curriculum), new { id = courseId });

            case CurriculumOperationStatus.NotFound:
                if (isAjax) return NotFound(new { success = false, message = result.Message });
                TempData["ErrorMessage"] = result.Message;
                return RedirectToAction(nameof(Curriculum), new { id = courseId });

            case CurriculumOperationStatus.ValidationError:
            case CurriculumOperationStatus.Failed:
            default:
                if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
                TempData["ErrorMessage"] = result.Message;
                return RedirectToAction(nameof(Curriculum), new { id = courseId });
        }
    }

    [HttpGet]
    public async Task<IActionResult> GetModuleLessonsJson(int id)
    {
        if (id <= 0)
        {
            return BadRequest(new { success = false, message = "Invalid module ID." });
        }

        if (_curriculumService == null)
        {
            return StatusCode(500, new { success = false, message = "Curriculum service is unavailable." });
        }

        var resolvedCourseId = await ResolveCourseIdFromChapterAsync(id);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult(forceJson: true);
        }

        var lessons = await _curriculumService.GetLessonsByChapterIdAsync(id);
        if (lessons == null)
        {
            return NotFound(new { success = false, message = "Module not found." });
        }

        return Json(new { success = true, moduleId = id, lessons });
    }

    [HttpGet]
    public async Task<IActionResult> GetLessonJson(int id, int? courseId = null, int? chapterId = null)
    {
        if (id <= 0)
        {
            return BadRequest(new { success = false, message = "Invalid lesson ID." });
        }

        if (_curriculumService == null)
        {
            return Json(new { success = false, message = "Curriculum service is unavailable." });
        }

        var lesson = await _curriculumService.GetLessonAsync(id, chapterId, courseId);
        if (lesson == null)
        {
            return NotFound(new { success = false, message = "Lesson not found." });
        }

        if (!await CanManageCourseAsync(lesson.CourseId))
        {
            return ForbiddenResult(forceJson: true);
        }

        return Json(new
        {
            success = true,
            lesson = new
            {
                courseItemId = lesson.CourseItemId,
                lessonId = lesson.LessonId,
                chapterId = lesson.ChapterId,
                courseId = lesson.CourseId,
                title = lesson.Title,
                position = lesson.Position,
                videoUrl = AUBDigitalAcademy.Services.Implementations.VideoStorageService.NormalizeInternalVideoUrl(lesson.VideoUrl) ?? "",
                contentHtml = lesson.ContentHtml ?? "",
                prerequisiteItemIds = lesson.PrerequisiteItemIds
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(536_870_912)]
    [RequestFormLimits(MultipartBodyLengthLimit = 536_870_912)]
    public async Task<IActionResult> CreateLesson(LessonCreateViewModel model)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            if (isAjax)
            {
                return Json(new { success = false, message = "Please provide valid lesson information.", errors });
            }
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid lesson data.";
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (_curriculumService == null)
        {
            var serviceErr = "Curriculum service is unavailable.";
            if (isAjax) return Json(new { success = false, message = serviceErr });
            TempData["ErrorMessage"] = serviceErr;
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        var resolvedCourseId = await ResolveCourseIdFromChapterAsync(model.ChapterId) ?? (model.CourseId > 0 ? model.CourseId : null);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        string? uploadedVideoUrl = null;
        if (model.VideoFile != null && model.VideoFile.Length > 0)
        {
            if (_videoStorageService == null)
            {
                const string err = "Video storage service is unavailable.";
                if (isAjax) return Json(new { success = false, message = err });
                TempData["ErrorMessage"] = err;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }

            var saveVideo = await _videoStorageService.SaveVideoFileAsync(model.VideoFile);
            if (!saveVideo.Success)
            {
                if (isAjax) return Json(new { success = false, message = saveVideo.ErrorMessage });
                TempData["ErrorMessage"] = saveVideo.ErrorMessage;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }

            uploadedVideoUrl = saveVideo.VideoUrl;
            model.VideoUrl = uploadedVideoUrl;
        }
        else if (!string.IsNullOrWhiteSpace(model.VideoUrl) &&
                 !AUBDigitalAcademy.Services.Implementations.VideoStorageService.IsInternalVideoUrl(model.VideoUrl))
        {
            const string externalErr = "External video URLs are not supported. Please upload a local MP4, WebM, or OGG video file.";
            if (isAjax) return Json(new { success = false, message = externalErr });
            TempData["ErrorMessage"] = externalErr;
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        var result = await _curriculumService.CreateLessonAsync(model);
        if (!result.IsSuccess && uploadedVideoUrl != null && _videoStorageService != null)
        {
            await _videoStorageService.DeleteVideoFileAsync(uploadedVideoUrl);
        }

        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    lessonId = result.EntityId,
                    lessonTitle = result.EntityTitle,
                    chapterId = model.ChapterId,
                    courseId = model.CourseId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = model.CourseId })
                });
            }
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (isAjax)
        {
            return Json(new { success = false, message = result.Message, errors = result.Errors });
        }

        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(536_870_912)]
    [RequestFormLimits(MultipartBodyLengthLimit = 536_870_912)]
    public async Task<IActionResult> EditLesson(LessonEditViewModel model)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            if (isAjax)
            {
                return Json(new { success = false, message = "Please provide valid lesson information.", errors });
            }
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid lesson data.";
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (_curriculumService == null)
        {
            var serviceErr = "Curriculum service is unavailable.";
            if (isAjax) return Json(new { success = false, message = serviceErr });
            TempData["ErrorMessage"] = serviceErr;
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        int targetLessonId = model.CourseItemId > 0 ? model.CourseItemId : model.LessonId;
        var resolvedCourseId = await ResolveCourseIdFromCourseItemAsync(targetLessonId, ItemType.Lesson, alsoCheckLessonId: true);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var existingLesson = await _curriculumService.GetLessonAsync(targetLessonId);
        string? oldVideoUrl = existingLesson?.VideoUrl;
        string? newlyUploadedVideoUrl = null;

        if (model.VideoFile != null && model.VideoFile.Length > 0)
        {
            if (_videoStorageService == null)
            {
                const string err = "Video storage service is unavailable.";
                if (isAjax) return Json(new { success = false, message = err });
                TempData["ErrorMessage"] = err;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }

            var saveVideo = await _videoStorageService.SaveVideoFileAsync(model.VideoFile);
            if (!saveVideo.Success)
            {
                if (isAjax) return Json(new { success = false, message = saveVideo.ErrorMessage });
                TempData["ErrorMessage"] = saveVideo.ErrorMessage;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }

            newlyUploadedVideoUrl = saveVideo.VideoUrl;
            model.VideoUrl = newlyUploadedVideoUrl;
        }
        else if (model.RemoveVideo)
        {
            model.VideoUrl = null;
        }
        else
        {
            var normalizedExisting = AUBDigitalAcademy.Services.Implementations.VideoStorageService.NormalizeInternalVideoUrl(oldVideoUrl);
            if (!string.IsNullOrWhiteSpace(model.VideoUrl) &&
                !AUBDigitalAcademy.Services.Implementations.VideoStorageService.IsInternalVideoUrl(model.VideoUrl) &&
                !string.Equals(model.VideoUrl.Trim(), oldVideoUrl?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                const string externalErr = "External video URLs are not supported. Please upload a local MP4, WebM, or OGG video file.";
                if (isAjax) return Json(new { success = false, message = externalErr });
                TempData["ErrorMessage"] = externalErr;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }
            model.VideoUrl = normalizedExisting;
        }

        var result = await _curriculumService.UpdateLessonAsync(model);
        if (result.IsSuccess)
        {
            if (_videoStorageService != null && !string.IsNullOrWhiteSpace(oldVideoUrl) &&
                (newlyUploadedVideoUrl != null || model.RemoveVideo))
            {
                await _videoStorageService.DeleteVideoFileAsync(oldVideoUrl);
            }
        }
        else if (newlyUploadedVideoUrl != null && _videoStorageService != null)
        {
            await _videoStorageService.DeleteVideoFileAsync(newlyUploadedVideoUrl);
        }

        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    lessonId = result.EntityId,
                    lessonTitle = result.EntityTitle,
                    courseId = model.CourseId,
                    chapterId = model.ChapterId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = model.CourseId })
                });
            }
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (isAjax)
        {
            return Json(new { success = false, message = result.Message, errors = result.Errors });
        }

        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetCourseAccessMode(int courseId, CourseAccessMode mode)
    {
        if (courseId <= 0)
        {
            return BadRequest(new { success = false, message = "Invalid course ID." });
        }

        if (!await CanManageCourseAsync(courseId))
        {
            return ForbiddenResult(forceJson: true);
        }

        var currentUserId = GetCurrentUserId() ?? string.Empty;
        var isAdmin = User.IsInRole("Admin");

        var result = await _curriculumService.UpdateCourseAccessModeAsync(courseId, mode, currentUserId, isAdmin);
        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            return Json(new { success = true, message = result.Message, mode = mode.ToString() });
        }

        return BadRequest(new { success = false, message = result.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateItemPrerequisites(int courseItemId, [FromForm] List<int>? prerequisiteItemIds)
    {
        if (courseItemId <= 0)
        {
            return BadRequest(new { success = false, message = "Invalid course item ID." });
        }

        var resolvedCourseId = await _academicLookupService.ResolveCourseIdFromCourseItemAsync(courseItemId);
        if (!resolvedCourseId.HasValue)
        {
            return NotFound(new { success = false, message = "Course item not found." });
        }

        if (!await CanManageCourseAsync(resolvedCourseId.Value))
        {
            return ForbiddenResult(forceJson: true);
        }

        var currentUserId = GetCurrentUserId() ?? string.Empty;
        var isAdmin = User.IsInRole("Admin");

        var result = await _curriculumService.SetItemPrerequisitesAsync(courseItemId, prerequisiteItemIds ?? new List<int>(), currentUserId, isAdmin);
        if (result.IsSuccess)
        {
            return Json(new { success = true, message = result.Message, courseItemId });
        }

        return BadRequest(new { success = false, message = result.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteLesson(int id, int courseId = 0, int? chapterId = null)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        if (id <= 0)
        {
            var invalidMsg = "Invalid lesson ID.";
            if (isAjax) return BadRequest(new { success = false, message = invalidMsg });
            TempData["ErrorMessage"] = invalidMsg;
            return courseId > 0
                ? RedirectToAction(nameof(Curriculum), new { id = courseId })
                : RedirectToAction(nameof(Course));
        }

        if (_curriculumService == null)
        {
            var serviceErr = "Curriculum service is unavailable.";
            if (isAjax) return Json(new { success = false, message = serviceErr });
            TempData["ErrorMessage"] = serviceErr;
            return courseId > 0
                ? RedirectToAction(nameof(Curriculum), new { id = courseId })
                : RedirectToAction(nameof(Course));
        }

        var resolvedCourseId = await ResolveCourseIdFromCourseItemAsync(id, ItemType.Lesson, alsoCheckLessonId: true);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var result = await _curriculumService.DeleteLessonAsync(
            id,
            chapterId > 0 ? chapterId : null,
            courseId > 0 ? courseId : null);

        switch (result.Status)
        {
            case CurriculumOperationStatus.Success:
                TempData["SuccessMessage"] = result.Message;
                if (isAjax)
                {
                    return Json(new
                    {
                        success = true,
                        message = result.Message,
                        lessonId = id,
                        courseId = courseId,
                        redirectUrl = Url.Action(nameof(Curriculum), new { id = courseId })
                    });
                }
                return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));

            case CurriculumOperationStatus.BlockedByStudentData:
                if (isAjax)
                {
                    return Json(new
                    {
                        success = false,
                        blocked = true,
                        message = result.Message,
                        lessonId = id,
                        progressCount = result.ProgressCount
                    });
                }
                TempData["ErrorMessage"] = result.Message;
                return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));

            case CurriculumOperationStatus.NotFound:
                if (isAjax) return NotFound(new { success = false, message = result.Message });
                TempData["ErrorMessage"] = result.Message;
                return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));

            case CurriculumOperationStatus.ValidationError:
            case CurriculumOperationStatus.Failed:
            default:
                if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
                TempData["ErrorMessage"] = result.Message;
                return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));
        }
    }

    // =========================================================================
    // QUIZ MANAGEMENT ACTIONS
    // =========================================================================

    [HttpGet]
    public async Task<IActionResult> GetQuizJson(int id, int? courseId = null, int? chapterId = null)
    {
        if (id <= 0) return BadRequest(new { success = false, message = "Invalid quiz ID." });
        var quiz = await _curriculumService.GetQuizAsync(id, chapterId, courseId);
        if (quiz == null) return NotFound(new { success = false, message = "Quiz not found." });
        if (!await CanManageCourseAsync(quiz.CourseId)) return ForbiddenResult(forceJson: true);
        return Json(new { success = true, quiz });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateQuiz(QuizCreateViewModel model)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            if (isAjax) return Json(new { success = false, message = "Please provide valid quiz information.", errors });
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid quiz data.";
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        var resolvedCourseId = await ResolveCourseIdFromChapterAsync(model.ChapterId) ?? (model.CourseId > 0 ? model.CourseId : null);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var result = await _curriculumService.CreateQuizAsync(model);
        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    courseItemId = result.EntityId,
                    courseId = model.CourseId,
                    chapterId = model.ChapterId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = model.CourseId })
                });
            }
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditQuiz(QuizEditViewModel model)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            if (isAjax) return Json(new { success = false, message = "Please provide valid quiz information.", errors });
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid quiz data.";
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        var resolvedCourseId = await ResolveCourseIdFromCourseItemAsync(model.CourseItemId, ItemType.Quiz);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var result = await _curriculumService.UpdateQuizAsync(model);
        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    courseItemId = model.CourseItemId,
                    courseId = model.CourseId,
                    chapterId = model.ChapterId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = model.CourseId })
                });
            }
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteQuiz(int id, int courseId = 0, int? chapterId = null)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        if (id <= 0)
        {
            var invalidMsg = "Invalid quiz ID.";
            if (isAjax) return BadRequest(new { success = false, message = invalidMsg });
            TempData["ErrorMessage"] = invalidMsg;
            return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));
        }

        var resolvedCourseId = await ResolveCourseIdFromCourseItemAsync(id, ItemType.Quiz);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var result = await _curriculumService.DeleteQuizAsync(id, chapterId > 0 ? chapterId : null, courseId > 0 ? courseId : null);
        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    courseItemId = id,
                    courseId = courseId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = courseId })
                });
            }
            return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));
        }

        if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
        TempData["ErrorMessage"] = result.Message;
        return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));
    }

    // ==========================================
    // RESOURCE / BOOK ACTIONS
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> GetBookJson(int id)
    {
        if (id <= 0) return BadRequest(new { success = false, message = "Invalid resource ID." });
        var book = await _curriculumService.GetBookByIdAsync(id);
        if (book == null) return NotFound(new { success = false, message = "Resource not found." });
        if (!await CanManageCourseAsync(book.CourseId)) return ForbiddenResult(forceJson: true);
        book.FileUrl = AUBDigitalAcademy.Services.Implementations.BookStorageService.NormalizeInternalBookPdfUrl(book.FileUrl) ?? string.Empty;
        book.FileType = "PDF";
        return Json(new { success = true, book });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(60_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 60_000_000)]
    public async Task<IActionResult> CreateBook(BookCreateViewModel model)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            if (isAjax) return Json(new { success = false, message = "Please provide valid resource information.", errors });
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid resource data.";
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        var resolvedCourseId = await ResolveCourseIdFromChapterAsync(model.ChapterId) ?? (model.CourseId > 0 ? model.CourseId : null);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        string? uploadedBookUrl = null;
        if (model.BookFile != null && model.BookFile.Length > 0)
        {
            if (_bookStorageService == null)
            {
                const string err = "Book PDF storage service is unavailable.";
                if (isAjax) return Json(new { success = false, message = err });
                TempData["ErrorMessage"] = err;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }

            var saveBook = await _bookStorageService.SaveBookPdfAsync(model.BookFile);
            if (!saveBook.Success)
            {
                if (isAjax) return Json(new { success = false, message = saveBook.ErrorMessage });
                TempData["ErrorMessage"] = saveBook.ErrorMessage;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }

            uploadedBookUrl = saveBook.FileUrl;
            model.FileUrl = uploadedBookUrl!;
            model.FileSize = saveBook.FileSize;
            model.FileType = "PDF";
        }
        else if (!AUBDigitalAcademy.Services.Implementations.BookStorageService.IsInternalBookPdfUrl(model.FileUrl))
        {
            const string pdfRequiredErr = "Please upload a PDF file from your device (external URLs and non-PDF formats are not supported).";
            if (isAjax) return Json(new { success = false, message = pdfRequiredErr });
            TempData["ErrorMessage"] = pdfRequiredErr;
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        var result = await _curriculumService.CreateBookAsync(model);
        if (!result.IsSuccess && uploadedBookUrl != null && _bookStorageService != null)
        {
            await _bookStorageService.DeleteBookFileAsync(uploadedBookUrl);
        }

        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    courseItemId = result.EntityId,
                    courseId = model.CourseId,
                    chapterId = model.ChapterId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = model.CourseId })
                });
            }
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(60_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 60_000_000)]
    public async Task<IActionResult> EditBook(BookEditViewModel model)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            if (isAjax) return Json(new { success = false, message = "Please provide valid resource information.", errors });
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid resource data.";
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        var resolvedCourseId = await ResolveCourseIdFromCourseItemAsync(model.CourseItemId);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var existingBook = await _curriculumService.GetBookByIdAsync(model.CourseItemId);
        string? oldFileUrl = existingBook?.FileUrl;
        string? newlyUploadedBookUrl = null;

        if (model.BookFile != null && model.BookFile.Length > 0)
        {
            if (_bookStorageService == null)
            {
                const string err = "Book PDF storage service is unavailable.";
                if (isAjax) return Json(new { success = false, message = err });
                TempData["ErrorMessage"] = err;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }

            var saveBook = await _bookStorageService.SaveBookPdfAsync(model.BookFile);
            if (!saveBook.Success)
            {
                if (isAjax) return Json(new { success = false, message = saveBook.ErrorMessage });
                TempData["ErrorMessage"] = saveBook.ErrorMessage;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }

            newlyUploadedBookUrl = saveBook.FileUrl;
            model.FileUrl = newlyUploadedBookUrl!;
            model.FileSize = saveBook.FileSize;
            model.FileType = "PDF";
        }
        else
        {
            var normalizedExisting = AUBDigitalAcademy.Services.Implementations.BookStorageService.NormalizeInternalBookPdfUrl(oldFileUrl);
            if (!string.IsNullOrWhiteSpace(model.FileUrl) &&
                !AUBDigitalAcademy.Services.Implementations.BookStorageService.IsInternalBookPdfUrl(model.FileUrl) &&
                !string.Equals(model.FileUrl.Trim(), oldFileUrl?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                const string externalErr = "External URLs and non-PDF formats are not supported. Please upload a PDF file from your device.";
                if (isAjax) return Json(new { success = false, message = externalErr });
                TempData["ErrorMessage"] = externalErr;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }

            if (normalizedExisting == null)
            {
                const string missingPdfErr = "Please upload a PDF file from your device for this book resource.";
                if (isAjax) return Json(new { success = false, message = missingPdfErr });
                TempData["ErrorMessage"] = missingPdfErr;
                return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
            }

            model.FileUrl = normalizedExisting;
            model.FileSize ??= existingBook?.FileSize;
            model.FileType = "PDF";
        }

        var result = await _curriculumService.UpdateBookAsync(model);
        if (result.IsSuccess)
        {
            if (_bookStorageService != null && newlyUploadedBookUrl != null && !string.IsNullOrWhiteSpace(oldFileUrl))
            {
                await _bookStorageService.DeleteBookFileAsync(oldFileUrl);
            }

            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    courseItemId = model.CourseItemId,
                    courseId = model.CourseId,
                    chapterId = model.ChapterId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = model.CourseId })
                });
            }
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }
        else if (newlyUploadedBookUrl != null && _bookStorageService != null)
        {
            await _bookStorageService.DeleteBookFileAsync(newlyUploadedBookUrl);
        }

        if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteBook(int id, int courseId = 0, int? chapterId = null)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        if (id <= 0)
        {
            var invalidMsg = "Invalid resource ID.";
            if (isAjax) return BadRequest(new { success = false, message = invalidMsg });
            TempData["ErrorMessage"] = invalidMsg;
            return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));
        }

        var resolvedCourseId = await ResolveCourseIdFromCourseItemAsync(id);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var existingBook = await _curriculumService.GetBookByIdAsync(id);
        var result = await _curriculumService.DeleteBookAsync(id, chapterId > 0 ? chapterId : null, courseId > 0 ? courseId : null);
        if (result.IsSuccess)
        {
            if (_bookStorageService != null && existingBook != null)
            {
                await _bookStorageService.DeleteBookFileAsync(existingBook.FileUrl);
            }

            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    courseItemId = id,
                    courseId = courseId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = courseId })
                });
            }
            return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));
        }

        if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
        TempData["ErrorMessage"] = result.Message;
        return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));
    }

    // ==========================================
    // ASSIGNMENT ACTIONS
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> GetAssignmentJson(int id)
    {
        if (id <= 0) return BadRequest(new { success = false, message = "Invalid assignment ID." });
        var assignment = await _curriculumService.GetAssignmentByIdAsync(id);
        if (assignment == null) return NotFound(new { success = false, message = "Assignment not found." });
        if (!await CanManageCourseAsync(assignment.CourseId)) return ForbiddenResult(forceJson: true);
        return Json(new { success = true, assignment });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAssignment(AssignmentCreateViewModel model)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            if (isAjax) return Json(new { success = false, message = "Please provide valid assignment information.", errors });
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid assignment data.";
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        var resolvedCourseId = await ResolveCourseIdFromChapterAsync(model.ChapterId) ?? (model.CourseId > 0 ? model.CourseId : null);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var result = await _curriculumService.CreateAssignmentAsync(model);
        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    courseItemId = result.EntityId,
                    courseId = model.CourseId,
                    chapterId = model.ChapterId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = model.CourseId })
                });
            }
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditAssignment(AssignmentEditViewModel model)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            if (isAjax) return Json(new { success = false, message = "Please provide valid assignment information.", errors });
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid assignment data.";
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        var resolvedCourseId = await ResolveCourseIdFromCourseItemAsync(model.CourseItemId);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var result = await _curriculumService.UpdateAssignmentAsync(model);
        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    courseItemId = model.CourseItemId,
                    courseId = model.CourseId,
                    chapterId = model.ChapterId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = model.CourseId })
                });
            }
            return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
        }

        if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
        TempData["ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Curriculum), new { id = model.CourseId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAssignment(int id, int courseId = 0, int? chapterId = null)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        if (id <= 0)
        {
            var invalidMsg = "Invalid assignment ID.";
            if (isAjax) return BadRequest(new { success = false, message = invalidMsg });
            TempData["ErrorMessage"] = invalidMsg;
            return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));
        }

        var resolvedCourseId = await ResolveCourseIdFromCourseItemAsync(id);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult();
        }

        var result = await _curriculumService.DeleteAssignmentAsync(id, chapterId > 0 ? chapterId : null, courseId > 0 ? courseId : null);
        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
            if (isAjax)
            {
                return Json(new
                {
                    success = true,
                    message = result.Message,
                    courseItemId = id,
                    courseId = courseId,
                    redirectUrl = Url.Action(nameof(Curriculum), new { id = courseId })
                });
            }
            return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));
        }

        if (isAjax) return Json(new { success = false, message = result.Message, errors = result.Errors });
        TempData["ErrorMessage"] = result.Message;
        return courseId > 0 ? RedirectToAction(nameof(Curriculum), new { id = courseId }) : RedirectToAction(nameof(Course));
    }

    // =========================================================================
    // QUIZ QUESTIONS MANAGEMENT ACTIONS
    // =========================================================================

    [HttpGet]
    public async Task<IActionResult> QuizQuestions(int id)
    {
        if (id <= 0) return NotFound("Invalid Quiz ID.");

        var model = await _curriculumService.GetQuizQuestionsAsync(id);
        if (model == null)
        {
            // Check if id is CourseItemId
            var resolvedQuizId = await _academicLookupService.GetQuizIdByCourseItemIdAsync(id);
            if (resolvedQuizId.HasValue)
            {
                model = await _curriculumService.GetQuizQuestionsAsync(resolvedQuizId.Value);
            }
        }

        if (model == null)
        {
            TempData["ErrorMessage"] = "Quiz not found.";
            return RedirectToAction(nameof(Course));
        }

        if (!await CanManageCourseAsync(model.CourseId))
        {
            return Forbid();
        }

        ViewData["Title"] = $"Manage Questions: {model.QuizTitle}";
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> GetQuestionJson(int id)
    {
        if (id <= 0) return BadRequest(new { success = false, message = "Invalid question ID." });
        var resolvedCourseId = await ResolveCourseIdFromQuestionAsync(id);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return ForbiddenResult(forceJson: true);
        }

        var question = await _curriculumService.GetQuestionByIdAsync(id);
        if (question == null) return NotFound(new { success = false, message = "Question not found." });
        return Json(new { success = true, question });
    }

    private void ClearOptionErrorsForEssay(QuestionViewModel model)
    {
        if (model?.Type != QuestionType.Essay) return;

        foreach (var key in ModelState.Keys.Where(k => k.StartsWith("Options", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            ModelState.Remove(key);
        }
        model.Options?.Clear();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddQuestion(QuestionViewModel model)
    {
        ClearOptionErrorsForEssay(model);

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid question data.";
            return RedirectToAction(nameof(QuizQuestions), new { id = model.QuizId });
        }

        var resolvedCourseId = await ResolveCourseIdFromQuizAsync(model.QuizId);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return Forbid();
        }

        var result = await _curriculumService.AddQuestionAsync(model.QuizId, model);
        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
        }
        else
        {
            TempData["ErrorMessage"] = result.Message;
        }
        return RedirectToAction(nameof(QuizQuestions), new { id = model.QuizId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditQuestion(QuestionViewModel model)
    {
        ClearOptionErrorsForEssay(model);

        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            TempData["ErrorMessage"] = errors.FirstOrDefault() ?? "Invalid question data.";
            return RedirectToAction(nameof(QuizQuestions), new { id = model.QuizId });
        }

        var resolvedCourseId = await ResolveCourseIdFromQuestionAsync(model.Id);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return Forbid();
        }

        var quizCourseId = await ResolveCourseIdFromQuizAsync(model.QuizId);
        if (quizCourseId.HasValue && !await CanManageCourseAsync(quizCourseId))
        {
            return Forbid();
        }

        var result = await _curriculumService.UpdateQuestionAsync(model);
        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
        }
        else
        {
            TempData["ErrorMessage"] = result.Message;
        }
        return RedirectToAction(nameof(QuizQuestions), new { id = model.QuizId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteQuestion(int id, int quizId)
    {
        if (id <= 0 || quizId <= 0)
        {
            TempData["ErrorMessage"] = "Invalid Question ID or Quiz ID.";
            return RedirectToAction(nameof(QuizQuestions), new { id = quizId });
        }

        var resolvedCourseId = await ResolveCourseIdFromQuestionAsync(id);
        if (resolvedCourseId.HasValue && !await CanManageCourseAsync(resolvedCourseId))
        {
            return Forbid();
        }

        var result = await _curriculumService.DeleteQuestionAsync(id, quizId);
        if (result.IsSuccess)
        {
            TempData["SuccessMessage"] = result.Message;
        }
        else
        {
            TempData["ErrorMessage"] = result.Message;
        }
        return RedirectToAction(nameof(QuizQuestions), new { id = quizId });
    }

    private async Task<CourseManagementViewModel> BuildCourseManagementViewModelAsync(
        CourseCreateViewModel? existingCreateModel = null,
        CourseEditViewModel? existingEditModel = null,
        string? status = null,
        string? search = null,
        int? categoryId = null,
        int page = 1,
        int pageSize = 20)
    {
        var (paged, summary) = await _courseService.GetCoursesPagedAsync(status, search, categoryId, page, pageSize);
        var createModel = existingCreateModel ?? new CourseCreateViewModel();
        await PopulateDropdownsAsync(createModel);

        var editModel = existingEditModel ?? new CourseEditViewModel();
        await PopulateDropdownsAsync(editModel);

        return new CourseManagementViewModel
        {
            Courses = paged.Items,
            CreateModel = createModel,
            EditModel = editModel,
            TotalCoursesCount = summary.TotalCourses,
            PublishedCoursesCount = summary.PublishedCourses,
            DraftCoursesCount = summary.DraftCourses,
            ArchivedCoursesCount = summary.ArchivedCourses,
            TotalModulesCount = summary.TotalModules,
            TotalLessonsCount = summary.TotalItems,
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalFilteredCount = paged.TotalCount,
            CurrentStatus = string.IsNullOrWhiteSpace(status) ? "all" : status.Trim().ToLowerInvariant(),
            CurrentSearch = search?.Trim() ?? string.Empty,
            CurrentCategoryId = categoryId
        };
    }

    // Lookup & Dropdown population helpers shared by Create and Edit
    private Task PopulateDropdownsAsync(ICourseDropdownOptions model)
        => _academicLookupService.PopulateCourseDropdownsAsync(model, _userManager);

    private async Task ValidateCourseReferenceOptionsAsync(
        string prefix,
        string? teacherId,
        int majorId,
        int semesterId,
        int? categoryId)
    {
        var (teacherExists, majorExists, semesterExists, categoryExists) =
            await _academicLookupService.ValidateCourseReferencesAsync(teacherId, majorId, semesterId, categoryId);

        if (string.IsNullOrWhiteSpace(teacherId))
        {
            ModelState.AddModelError($"{prefix}.TeacherId", "Please select a teacher.");
            ModelState.AddModelError("TeacherId", "Please select a teacher.");
        }
        else if (!teacherExists)
        {
            ModelState.AddModelError($"{prefix}.TeacherId", "The selected teacher does not exist.");
            ModelState.AddModelError("TeacherId", "The selected teacher does not exist.");
        }

        if (majorId <= 0)
        {
            ModelState.AddModelError($"{prefix}.MajorId", "Please select a major.");
            ModelState.AddModelError("MajorId", "Please select a major.");
        }
        else if (!majorExists)
        {
            ModelState.AddModelError($"{prefix}.MajorId", "The selected major does not exist.");
            ModelState.AddModelError("MajorId", "The selected major does not exist.");
        }

        if (semesterId <= 0)
        {
            ModelState.AddModelError($"{prefix}.SemesterId", "Please select a semester.");
            ModelState.AddModelError("SemesterId", "Please select a semester.");
        }
        else if (!semesterExists)
        {
            ModelState.AddModelError($"{prefix}.SemesterId", "The selected semester does not exist.");
            ModelState.AddModelError("SemesterId", "The selected semester does not exist.");
        }

        if (categoryId.HasValue && categoryId.Value > 0 && !categoryExists)
        {
            ModelState.AddModelError($"{prefix}.CategoryId", "The selected category does not exist.");
            ModelState.AddModelError("CategoryId", "The selected category does not exist.");
        }
    }

    // =========================================================================
    // PHASE 4 MODULE F — TEACHING ASSISTANT MANAGEMENT (ADMIN ONLY)
    // =========================================================================

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> GetCourseAssistantsJson(int id)
    {
        if (id <= 0)
        {
            return BadRequest(new { success = false, message = "Invalid course ID." });
        }

        var payload = await _academicLookupService.GetCourseAssistantsAsync(id, _userManager);
        if (payload == null)
        {
            return NotFound(new { success = false, message = "Course not found." });
        }

        return Json(new
        {
            success = true,
            courseId = payload.CourseId,
            courseCode = payload.CourseCode,
            courseTitle = payload.CourseTitle,
            teacherName = payload.TeacherName,
            teacherEmail = payload.TeacherEmail,
            assistants = payload.Assistants,
            availableCandidates = payload.AvailableCandidates
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignCourseAssistant(int courseId, string assistantId)
    {
        if (courseId <= 0 || string.IsNullOrWhiteSpace(assistantId))
        {
            return BadRequest(new { success = false, message = "Invalid course or assistant ID." });
        }

        var result = await _academicLookupService.AssignCourseAssistantAsync(courseId, assistantId, _userManager);
        if (!result.Success)
        {
            return result.NotFound
                ? NotFound(new { success = false, message = result.Message })
                : BadRequest(new { success = false, message = result.Message });
        }

        return Json(new { success = true, message = result.Message });
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UnassignCourseAssistant(int courseId, string assistantId)
    {
        if (courseId <= 0 || string.IsNullOrWhiteSpace(assistantId))
        {
            return BadRequest(new { success = false, message = "Invalid course or assistant ID." });
        }

        var result = await _academicLookupService.UnassignCourseAssistantAsync(courseId, assistantId);
        if (!result.Success)
        {
            return NotFound(new { success = false, message = result.Message });
        }

        return Json(new { success = true, message = result.Message });
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleAssistantCanGrade(int courseId, string assistantId, bool canGrade)
    {
        if (courseId <= 0 || string.IsNullOrWhiteSpace(assistantId))
        {
            return BadRequest(new { success = false, message = "Invalid course or assistant ID." });
        }

        var result = await _academicLookupService.ToggleAssistantCanGradeAsync(courseId, assistantId, canGrade);
        if (!result.Success)
        {
            return NotFound(new { success = false, message = result.Message });
        }

        return Json(new { success = true, canGrade = result.CanGrade, message = result.Message });
    }

    // =========================================================================
    // TASK-P2-01 — ACADEMIC LOOKUP CRUD (CATEGORIES, MAJORS, SEMESTERS)
    // =========================================================================

    private void ApplyLookupResultTempData(AcademicLookupOperationResult result)
    {
        if (result.Success)
        {
            TempData["SuccessMessage"] = result.Message;
        }
        else
        {
            TempData["ErrorMessage"] = result.Message;
        }
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> Category()
    {
        ViewData["Title"] = "Academic Categories";
        ViewData["ActivePage"] = "Academic";

        var categories = await _academicLookupService.GetCategoriesWithMajorsAsync();
        return View(categories);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCategory(string name)
    {
        ApplyLookupResultTempData(await _academicLookupService.CreateCategoryAsync(name));
        return RedirectToAction(nameof(Category));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditCategory(int id, string name)
    {
        ApplyLookupResultTempData(await _academicLookupService.EditCategoryAsync(id, name));
        return RedirectToAction(nameof(Category));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteCategory(int id)
    {
        ApplyLookupResultTempData(await _academicLookupService.DeleteCategoryAsync(id));
        return RedirectToAction(nameof(Category));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> Major()
    {
        ViewData["Title"] = "Academic Majors";
        ViewData["ActivePage"] = "Academic";

        var (majors, categories) = await _academicLookupService.GetMajorsWithCategoriesAsync();
        ViewBag.Categories = categories;
        return View(majors);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateMajor(string name, string code, int categoryId)
    {
        ApplyLookupResultTempData(await _academicLookupService.CreateMajorAsync(name, code, categoryId));
        return RedirectToAction(nameof(Major));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditMajor(int id, string name, string code, int categoryId)
    {
        ApplyLookupResultTempData(await _academicLookupService.EditMajorAsync(id, name, code, categoryId));
        return RedirectToAction(nameof(Major));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteMajor(int id)
    {
        ApplyLookupResultTempData(await _academicLookupService.DeleteMajorAsync(id));
        return RedirectToAction(nameof(Major));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> Semester()
    {
        ViewData["Title"] = "Academic Semesters";
        ViewData["ActivePage"] = "Academic";

        var semesters = await _academicLookupService.GetSemestersWithCoursesAsync();
        return View(semesters);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSemester(string name, string code, DateTime startDate, DateTime endDate, bool isCurrent = false)
    {
        ApplyLookupResultTempData(await _academicLookupService.CreateSemesterAsync(name, code, startDate, endDate, isCurrent));
        return RedirectToAction(nameof(Semester));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditSemester(int id, string name, string code, DateTime startDate, DateTime endDate, bool isCurrent = false)
    {
        ApplyLookupResultTempData(await _academicLookupService.EditSemesterAsync(id, name, code, startDate, endDate, isCurrent));
        return RedirectToAction(nameof(Semester));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetCurrentSemester(int id)
    {
        ApplyLookupResultTempData(await _academicLookupService.SetCurrentSemesterAsync(id));
        return RedirectToAction(nameof(Semester));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSemester(int id)
    {
        ApplyLookupResultTempData(await _academicLookupService.DeleteSemesterAsync(id));
        return RedirectToAction(nameof(Semester));
    }
}
