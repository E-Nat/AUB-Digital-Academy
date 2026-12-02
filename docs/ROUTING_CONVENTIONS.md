# 🛣️ Routing & URL Naming Conventions

This document defines the official routing and URL design standards for **AUB Digital Academy**. Follow these rules when adding new controllers, views, or endpoints.

---

## 1. 🏛️ Core Route Taxonomy (Role-Based Prefixes)

Routes are structured hierarchically by role and operational domain:

| Domain / Role | Prefix | Target Audience | Example Routes |
|---|---|---|---|
| **Public Website** | `/` or `/Home` | Prospective students & general public | `/`, `/Home/Index`, `/Home/Privacy` |
| **Authentication** | `/Account` (alias `/Auth`) | All users (login, register, 2FA, password recovery) | `/Account/Login`, `/Account/Register`, `/Account/LinkTelegram`, `/Account/VerifyTelegram`, `/Account/ForgotPassword` |
| **API Auth** | `/api/Auth` | API clients & JWT consumers | `/api/Auth/login`, `/api/Auth/verify-2fa`, `/api/Auth/forgot-password`, `/api/Auth/me` (`/api/admin/me`) |
| **Profile & Security** | `/Profile` / `/Settings` | All authenticated users | `/Profile`, `/Settings/Profile`, `/Settings/StartGoogleLink`, `/Settings/StartGoogleUnlink` |
| **Notifications & Announcements** | `/Notifications` / `/Announcements` | Authenticated users (Admin & Teacher publish) | `/Notifications`, `/Announcements`, `/api/Notification/List`, `/Announcement/Create` |
| **Lesson Discussions** | `/Discussion` | Enrolled Students, Teachers, assigned TAs, Admins | `/Discussion/Lesson/{courseItemId}`, `/Discussion/CreateThread`, `/Discussion/CreateReply` |
| **Admin Operations** | `/Admin` | University Administrators | `/Admin`, `/Admin/Dashboard`, `/Admin/ExportDashboardPdf`, `/Admin/Files`, `/Admin/FinalGrades`, `/Admin/StudentTranscript/{studentId}`, `/Admin/ExportStudentTranscriptPdf/{studentId}`, `/Admin/LoginHistory`, `/Admin/Reports`, `/Admin/ExportReportsPdf`, `/Admin/Schedule`, `/Admin/Payments`, `/Admin/Invoices`, `/Admin/Payroll`, `/Admin/Settings` |
| **Academic Catalog** | `/Academic` | Admins (catalog/courses) & Teachers (owned curriculum) | `/Academic/Course`, `/Academic/Category`, `/Academic/Major`, `/Academic/Semester`, `/Academic/Curriculum/{id}`, `/Academic/QuizQuestions/{id}` |
| **Enrollment** | `/Enrollment` | Administrators & Course Staff (`CourseStudents`) | `/Enrollment`, `/Enrollment/Create`, `/Enrollment/CourseStudents/{id}` |
| **User Directory** | `/User` | Administrators | `/User`, `/User/Create`, `/User/Details/{id}`, `/User/Edit/{id}`, `/User/ResetPassword/{id}` |
| **Faculty Portal** | `/Teacher` | Teachers & Teaching Assistants (`Assistance`) | `/Teacher/Dashboard`, `/Teacher/Courses`, `/Teacher/CourseDetails/{id}` (`/Teacher/Courses/Details/{id}`), `/Teacher/Assignments`, `/Teacher/Quizzes`, `/Teacher/QuizSubmissions`, `/Teacher/Books`, `/Teacher/Grades`, `/Teacher/FinalGrades/{courseId?}` |
| **Student Portal** | `/Student` | Enrolled Students (and Admin read-only preview) | `/Student/Dashboard`, `/Student/MyCourses`, `/Student/Lesson/{id}`, `/Student/Video/{fileName}`, `/Student/BookFile/{fileName}.pdf`, `/Student/Quiz/{id}`, `/Student/Assignment/{id}`, `/Student/Grades`, `/Student/Transcript`, `/Student/ExportTranscriptPdf` |

---

## 2. 🔤 URL Casing & Formatting Rules

### A. Controller & Action Names
* In ASP.NET Core MVC, use **PascalCase** matching the Controller and Action method names:
  * ✅ `/Academic/CreateCourse`
  * ✅ `/Teacher/CourseDetails/12`
  * ✅ `/Student/MyCourses`
  * ❌ `/academic/create_course` *(avoid snake_case)*
  * ❌ `/Teacher/my-courses` *(except explicit REST API endpoints like `/api/Auth/verify-2fa`)*

### B. Route Parameters vs. Query Parameters
* **Use Route Parameters (`{id}`) for Resource Identification**:
  * ✅ `/Student/Lesson/42`
  * ✅ `/Enrollment/CourseStudents/10`
  * ✅ `/User/Details/usr_98124`
* **Use Query Parameters (`?key=value`) for Filtering, Searching, & Pagination**:
  * ✅ `/Academic/Course?page=1&pageSize=20&search=Cybersecurity`
  * ✅ `/Teacher/Grades?courseId=12&page=1`
  * ✅ `/Account/Login?returnUrl=%2FStudent%2FDashboard`

---

## 3. 🎯 Route Declarations in Controllers

### Standard Pattern (Convention + Explicit Routes)
Decorate controllers and actions clearly:

```csharp
namespace AUBDigitalAcademy.Controllers;

[Authorize(Roles = "Student,Admin")]
public class StudentController : Controller
{
    [HttpGet]
    public async Task<IActionResult> Dashboard()
    {
        // ...
        return View(viewModel);
    }

    [HttpGet]
    [Route("Student/Lesson/{lessonId:int}")]
    [Route("Student/Course/{courseId:int}/Lesson/{lessonId:int}")]
    public async Task<IActionResult> Lesson(int? courseId, int lessonId)
    {
        // ...
        return View(viewModel);
    }
}
```

---

## 4. ⚡ HTTP Verbs & Action Method Standards

Every action must explicitly declare its HTTP verb attribute:

```csharp
// 1. GET: Read-only, safe, idempotent (Renders View or returns Data)
[HttpGet]
public async Task<IActionResult> Edit(string id) { ... }

// 2. POST: State-altering operations (Creates, Updates, Deletes)
[HttpPost]
[ValidateAntiForgeryToken] // MANDATORY for all POST operations
public async Task<IActionResult> Edit(UserEditViewModel model) { ... }

// 3. POST/DELETE with Safe Delete Pattern:
[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> DeleteCourse(int id)
{
    var result = await _courseService.DeleteCourseAsync(id);
    if (!result.Success)
    {
        TempData["ErrorMessage"] = result.ErrorMessage;
        return RedirectToAction(nameof(Course));
    }
    TempData["SuccessMessage"] = "Course deleted successfully.";
    return RedirectToAction(nameof(Course));
}
```

---

## 5. 🔄 Dual Response Pattern (AJAX & HTML View Support)

Many interactive modals (e.g. Course Creation, Curriculum Authoring, Lesson Discussions) submit via AJAX (`fetch` / `XMLHttpRequest`). Controller actions should gracefully support both:

```csharp
[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> CreateCourse(CourseCreateViewModel createModel, string? submitAction = null)
{
    bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

    if (!ModelState.IsValid)
    {
        if (isAjax)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
            return Json(new { success = false, message = "Validation failed.", errors });
        }
        return View(createModel);
    }

    // ...
}
```

---

## 6. 🚫 Anti-Patterns to Avoid

| Anti-Pattern | Why It Is Dangerous | Correct Alternative |
|---|---|---|
| **Using `GET` for State Changes** (e.g. `/Course/Delete?id=5`) | Search engine crawlers or browser pre-fetching can trigger accidental deletion! | Always use `[HttpPost]` with `[ValidateAntiForgeryToken]`. |
| **Hardcoding Role-Specific URLs in Shared Scripts** | Sends unauthorized roles to restricted routes (`403`) or breaks if routes change. | Use ASP.NET Tag Helpers (`asp-controller`/`asp-action`) or `data-*` attributes populated by `Url.Action(...)`. |
| **Catch-All Ambiguous Routes** (e.g. `{controller}/{action}/{*catchall}`) | Interferes with Identity and attribute route resolution. | Use strongly constrained parameter routes like `{id:int}` or explicit `[Route(...)]` attributes. |
