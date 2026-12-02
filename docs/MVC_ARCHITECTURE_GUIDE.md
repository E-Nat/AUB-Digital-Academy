# 🏛️ MVC Architecture & Razor Guide

This guide explains how the Model-View-Controller (MVC) architecture is organized in **AUB Digital Academy**, including the Razor layout hierarchy, ViewModels, decomposed services, and static assets.

---

## 1. 🗂️ Project Directory Breakdown

```text
AUB-Digital-Academy/
├── 📁 Controllers/            # MVC & API Controllers (Academic, Account, Admin, Api/Auth,
│                              # Dashboard, Discussion, Enrollment, Home, Notification,
│                              # Settings, Student, Teacher, User)
├── 📁 Data/                   # EF Core ApplicationDbContext, 14 SQL Server Migrations, SeedData
├── 📁 Models/                 # Domain Entities (Course, User, Chapter, Quiz, QuizAttempt, FinalGrade, etc.)
│   ├── 📁 Enums/              # Domain Enums (CourseAccessMode, CourseStatus, ItemType,
│   │                          # QuestionType, QuizAttemptStatus, NotificationType, etc.)
│   └── 📁 ViewModels/         # Strongly-typed Razor ViewModels, PagedResult<T> & DTOs
├── 📁 Services/               # Decomposed Business Logic & Storage Layer
│   ├── 📁 Interfaces/         # Service contracts (ICurriculumAuthoringService, IQuizService,
│   │                          # IAssignmentService, IStudentLearningService, IGradebookService,
│   │                          # IFinalGradeService, IAcademicLookupService, IAdminService,
│   │                          # IAdminOperationsService, etc.)
│   └── 📁 Implementations/    # Concrete services + Video/Book/Assignment storage & HtmlSanitizer
├── 📁 Views/                  # Razor View Templates (.cshtml)
│   ├── 📁 Academic/           # Course, Category, Major, Semester, Curriculum, QuizQuestions
│   ├── 📁 Account/            # Login, Register, LinkTelegram, VerifyTelegram, ResetPassword
│   ├── 📁 Admin/              # Index, Files, FinalGrades, LoginHistory, Reports, Settings, Schedule,
│   │                          # Payments, Invoices, Payroll
│   ├── 📁 Enrollment/         # Enrollment list & CourseStudents roster
│   ├── 📁 Home/               # Public Landing Website & Privacy
│   ├── 📁 Notification/       # Notification Center & Announcements
│   ├── 📁 Settings/           # User /Profile & Google Security management
│   ├── 📁 Shared/             # Master Layouts (_Layout, _Sidebar, _WelcomeLayout, _AuthLayout) & _PaginationPartial
│   ├── 📁 Student/            # Student Workspace, Video/Book Players, Quiz, Grades & Transcript Views
│   ├── 📁 Teacher/            # Faculty Workspace, Submissions, Essay Grading, Gradebook & FinalGrades
│   └── 📁 User/               # User Management CRUD & ResetPassword
├── 📁 tests/                  # Dedicated xUnit test project (AUBDigitalAcademy.Tests)
└── 📁 wwwroot/                # Static assets (CSS, JS, Images, Logos, Vendored Bootstrap/jQuery)
```

---

## 2. 🎨 Razor Layout Hierarchy

The application uses dedicated, role-specific layouts located in [`Views/Shared/`](../Views/Shared):

| Layout File | Intended Use | Features |
|---|---|---|
| **`_Layout.cshtml`** | Authenticated Portals (Admin, Teacher, Assistance, Student) | Collapsible 240px SaaS sidebar (delegates Admin sidebar to `_Sidebar.cshtml`), dark/light theme switch (`data-bs-theme`), role-aware breadcrumbs, Admin-only `Ctrl+K` search (`data-search-url`), and live Phase 5C notification bell dropdown. |
| **`_WelcomeLayout.cshtml`** | Public Landing Page (`Home/Index`) | Transparent-to-solid sticky navbar, announcement bar, dynamic footer, smooth scroll anchors. |
| **`_AuthLayout.cshtml`** | Sign-In & Registration (`Account/*`) | Split-screen layout: Interactive constellation canvas on the left, authentication cards on the right. |

### Shared Partial Views:
* `_Sidebar.cshtml`: Administration Portal sidebar (Dashboard, Academic, Courses, Files, Exams, Enrollments, Schedule, Users, Teachers, Payments, Invoices, Payroll, Reports, Login Audit, Settings).
* `_PaginationPartial.cshtml`: Reusable server-side pagination bar bound to `PaginationViewModel`.
* `_ValidationScriptsPartial.cshtml`: Loads jQuery (`jquery.min.js`) before `jquery.validate` and `jquery.validate.unobtrusive`.

---

## 3. 📦 ViewModels vs. Domain Entities

| Concept | Domain Entity (`Models/`) | ViewModel (`Models/ViewModels/`) |
|---|---|---|
| **Purpose** | Mirrors database tables and relationships. | Mirrors what a specific UI page or form needs. |
| **Example** | `Course.cs` (contains DB keys, foreign keys, timestamps, navigation collections). | `CourseCreateViewModel.cs` (contains form fields, dropdown `SelectList` items, client validation attributes). |
| **Security** | Dangerous to bind directly to HTTP POST requests (risk of mass assignment). | Safe to bind because only intended fields are included. |

### Example: Building a ViewModel in a Controller

```csharp
[Authorize(Roles = "Admin")]
[HttpGet]
public async Task<IActionResult> Course(
    int page = 1,
    int pageSize = 20,
    CourseStatus? status = null,
    string? search = null,
    int? categoryId = null)
{
    var model = await BuildCourseManagementViewModelAsync(
        status: status,
        search: search,
        categoryId: categoryId,
        page: page,
        pageSize: pageSize);
    return View(model);
}
```

---

## 4. 🏷️ Razor Tag Helpers Reference

Always prefer ASP.NET Core Tag Helpers over raw HTML anchors or form tags:

```razor
<!-- ✅ Standard Controller Action Link -->
<a asp-controller="Academic" asp-action="Course" class="btn btn-primary">
    Manage Courses
</a>

<!-- ✅ Link with Route ID Parameter -->
<a asp-controller="Student" asp-action="Lesson" asp-route-lessonId="@lesson.Id">
    Start Lesson
</a>

<!-- ✅ Secure Anti-Forgery Form -->
<form asp-controller="Account" asp-action="Login" method="post">
    @Html.AntiForgeryToken()
    <div class="mb-3">
        <label asp-for="LoginId" class="form-label">Student ID</label>
        <input asp-for="LoginId" class="form-control" />
        <span asp-validation-for="LoginId" class="text-danger small"></span>
    </div>
    <button type="submit" class="btn btn-primary">Sign In</button>
</form>
```

---

## 5. 🌐 Serving Static Assets (`wwwroot/`)

All static files are hosted in `wwwroot/`:
* `css/`: Theme variables and role/page sheets (`site.css`, `admin.css`, `dashboard.css`, `home.css`, `home-animations.css`, `login-left.css`, `student.css`, `teacher.css`).
* `js/`: Page scripts (`site.js`, `dashboard.js`, `home.js`, `home-animations.js`, `login.js`, `login-left.js`).
* `lib/`: Vendored libraries (Bootstrap, jQuery, jQuery Validation).

### Cache Busting with `asp-append-version`
Always include `asp-append-version="true"` when linking local CSS and JS files in Razor views. This appends a unique SHA256 hash to the URL, guaranteeing users immediately receive updated assets when you deploy changes:

```razor
<link rel="stylesheet" href="~/css/site.css" asp-append-version="true" />
<script src="~/js/dashboard.js" asp-append-version="true"></script>
```
