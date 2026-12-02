# 💎 Clean Code Principles & C# Standards

This document establishes the C# and .NET 10 clean code standards for **AUB Digital Academy**. All developers should follow these rules to ensure maintainability, performance, and security.

---

## 1. 🏗️ Architecture Layering & Responsibilities

```text
┌──────────────────────────────────────────────────────────┐
│                   Controllers / Views                    │
│    (HTTP Handling, Routing, Model Validation, Razor)     │
└────────────────────────────┬─────────────────────────────┘
                             │ Calls
┌────────────────────────────▼─────────────────────────────┐
│                      Service Layer                       │
│   (Focused Domain Services, Storage, Telegram, Security) │
└────────────────────────────┬─────────────────────────────┘
                             │ Calls
┌────────────────────────────▼─────────────────────────────┐
│                       Data Layer                         │
│           (ApplicationDbContext & SQL Server 2022)       │
└──────────────────────────────────────────────────────────┘
```

### A. Controllers
* **Controllers must be thin**: Handle incoming HTTP requests, validate `ModelState`, enforce authorization/ownership boundaries, delegate work to services, and return an `IActionResult` (`View`, `Json`, `Redirect`, `File`).
* Do not write business logic, complex EF Core projections, or Telegram API calls directly in controllers.

### B. Services (`Services/Interfaces/` & `Services/Implementations/`)
* Keep services focused and single-purpose (e.g., `ICourseService`, `IAcademicLookupService`, `ICurriculumAuthoringService`, `IQuizService`, `IAssignmentService`, `IStudentLearningService`, `IGradebookService`, `IAdminService`, `IAdminOperationsService`).
* Always define an interface (`I*Service`) paired with an implementation (`*Service`).
* Register services in `Program.cs` with the appropriate lifetime (`AddScoped` for DB-backed services, `AddSingleton` for stateless sanitizers, `AddHttpClient` for `ITelegramService`).

### C. Models vs. ViewModels (`Models/` vs `Models/ViewModels/`)
* **Domain Models (`Models/`)**: Represent database entities (`Course`, `Chapter`, `User`, `Enrollment`, `QuizAttempt`, `LoginHistory`).
* **ViewModels (`Models/ViewModels/`)**: Represent data shaped specifically for a Razor View or form submission.
* **Rule**: Never bind HTTP forms directly to Domain Models (prevents over-posting attacks). Always bind to a strongly typed ViewModel.

---

## 2. 🔌 Dependency Injection & Constructor Rules

### The Ambiguous Constructor Rule (Critical)
ASP.NET Core's DI engine (`ActivatorUtilities`) will throw an `InvalidOperationException` if a class has multiple constructors whose parameters can all be resolved by DI.

* **Rule**: If you provide an alternate constructor for unit tests or legacy facades, **always decorate the runtime DI constructor with `[ActivatorUtilitiesConstructor]`**:

```csharp
public class StudentController : Controller
{
    // Constructor 1: Alternate/test constructor
    public StudentController(...) { ... }

    // Constructor 2: Used by ASP.NET Core Runtime Dependency Injection
    [ActivatorUtilitiesConstructor]
    public StudentController(...) { ... }
}
```

---

## 3. ⚡ Async / Await Standards

All I/O operations (database queries, HTTP calls, file I/O) must be fully asynchronous.

* ✅ **Do**: Use `async Task<IActionResult>`, `await context.SaveChangesAsync()`, `await ToListAsync()`.
* ❌ **Never Do**: Call `.Result` or `.Wait()` on asynchronous tasks. This blocks the thread pool and can cause deadlocks!

```csharp
// ❌ ANTI-PATTERN: Blocking call
var courses = _context.Courses.ToList();
var user = _userManager.FindByIdAsync(id).Result;

// ✅ CLEAN PRACTICE: Non-blocking asynchronous execution
var courses = await _context.Courses.AsNoTracking().ToListAsync();
var user = await _userManager.FindByIdAsync(id);
```

---

## 4. 🚀 Entity Framework Core Performance Rules

### A. Use `AsNoTracking()` and SQL Projections for Read-Only Queries
When rendering pages or returning JSON where entities will not be modified or saved, use `.AsNoTracking()` and `.Select(...)` projections instead of loading entire entity graphs into memory:
```csharp
var courses = await _context.Courses
    .Include(c => c.Teacher)
    .Include(c => c.Major)
    .AsNoTracking()
    .ToListAsync();
```

### B. Prevent N+1 Query Traps & Use Server-Side Pagination
* Batch lookup queries (e.g., `EnrollmentService.GetActiveCourseIdsForStudentAsync` / `GetActiveStudentIdsForCourseAsync`) instead of querying inside `foreach` loops.
* Use `PagedResult<T>` and `PaginationViewModel` (`_PaginationPartial.cshtml`) for unbounded lists.

---

## 5. 🛡️ Security & Defensive Coding

1. **Anti-Forgery Protection**:
   * Every `<form>` submitting via POST must include `@Html.AntiForgeryToken()`.
   * Every POST/PUT/DELETE MVC action method must be decorated with `[ValidateAntiForgeryToken]`.
2. **Never Log Sensitive Information**:
   * Never log passwords, connection strings, JWT secrets, Telegram bot tokens, link secrets, or plaintext OTP verification codes in any environment.
   * Use `TelegramLogSanitizer` and `TelegramHttpClientLogger` for outbound bot communications.
3. **HTML & URL Sanitization**:
   * Sanitize rich HTML content and validate resource URLs through `IHtmlSanitizationService` (`HtmlSanitizer`) on write, read, and render boundaries.
4. **Safe Upload Storage Outside `wwwroot`**:
   * Store uploaded assignments, lesson videos, and PDF books under `App_Data/Uploads/` with GUID filenames, magic-byte validation, and authorized streaming routes.
5. **Safe Deletion Guardrails**:
   * Enforce business logic before deleting records (e.g., block deleting courses with active enrollments, or categories/majors/semesters with dependent courses) and return structured result records (`CourseDeleteResult`, `CurriculumOperationResult`, `EnrollmentOperationResult`).
6. **Data Protection Persistence**:
   * Persist Data Protection keys to disk (`App_Data/DataProtection-Keys`) so authentication cookies and time-limited tokens survive app restarts.
