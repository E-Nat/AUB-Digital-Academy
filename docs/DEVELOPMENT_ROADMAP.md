# AUB Digital Academy — Prioritized Development Roadmap

> **Generated:** 2026-11-26  
> **Last Updated:** 2026-12-03 (All P0–P4 roadmap tasks including Final Course Grades / Official PDF Reports completed and verified via `dotnet test` 67/67)  
> **Source Audit:** [`docs/FULL_PROJECT_AUDIT.md`](./FULL_PROJECT_AUDIT.md)  
> **Product Spec:** [`docs/project.md`](./project.md)

---

## Priority Classification

- **P0** — Critical bugs and security vulnerabilities
- **P1** — Core functionality and broken workflows
- **P2** — Missing features and incomplete modules
- **P3** — UI/UX improvements and performance optimization
- **P4** — Refactoring and technical debt

---

## Phase 1: P0 — Critical Security & Integrity Fixes

### `TASK-P0-01`: Fix API JWT Auth 2FA Bypass & Remove Hardcoded JWT Secret — **[COMPLETED 2026-11-26]**
- **Description:** Enforced mandatory Telegram 2FA (`POST /api/Auth/login` -> `POST /api/Auth/verify-2fa`) via shared `IAuthService` / `AuthService` and removed the hardcoded fallback HS256 JWT secret in `Controllers/Api/AuthController.cs`. Added lockout checks (`IsLockedOutAsync` / `AccessFailedAsync`), `nbf`/`iss`/`aud` validation, and fail-closed configuration validation when JWT secret is missing or under 32 bytes.
- **Affected files:** `Services/Interfaces/IAuthService.cs`, `Services/Implementations/AuthService.cs`, `Controllers/Api/AuthController.cs`, `Controllers/AccountController.cs`, `Services/Implementations/TelegramService.cs`, `appsettings.json`, `.env.example`, `docker-compose.yml`, `Program.cs`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/ApiAuth2FaIntegrationTestRunner.cs`
- **Verification:** `ApiAuth2Fa_Passes`, `AuthIntegration_Passes`, `RegistrationTelegram_Passes`.

### `TASK-P0-02`: Redact Telegram Bot Token from HTTP Client Logs & Harden OTP Logging — **[COMPLETED 2026-11-26]**
- **Description:** Removed default `HttpClient` URI loggers (`.RemoveAllLoggers()`) and attached `TelegramHttpClientLogger` (`IHttpClientAsyncLogger`) so the Telegram Bot token is never logged. Added `TelegramLogSanitizer` and `RedactedTelegramException` across `TelegramService` and `TelegramPollingService`, and suppressed plaintext OTPs from logs in all environments.
- **Affected files:** `Program.cs`, `appsettings.json`, `Services/Implementations/TelegramService.cs`, `Services/Implementations/TelegramPollingService.cs`, `Services/Implementations/TelegramLogSanitizer.cs`, `Services/Implementations/TelegramHttpClientLogger.cs`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/TelegramLogRedactionTestRunner.cs`
- **Verification:** `TelegramLogRedaction_Passes`, `--test-telegram-bot`, `--test-telegram-polling`.

### `TASK-P0-03`: Sanitize HTML Lesson Content & Fix Frontend Stored XSS Vectors — **[COMPLETED 2026-11-26]**
- **Description:** Added `IHtmlSanitizationService` / `HtmlSanitizationService` backed by `Ganss.Xss` (`HtmlSanitizer` `11.0.26`) with explicit educational HTML allowlists and URL validation on write, read, and render boundaries. Replaced `innerHTML` concatenation in `Views/Academic/Course.cshtml` TA modal with safe DOM APIs (`document.createElement`, `textContent`, `replaceChildren`).
- **Affected files:** `AUBDigitalAcademy.csproj`, `Program.cs`, `Services/Interfaces/IHtmlSanitizationService.cs`, `Services/Implementations/HtmlSanitizationService.cs`, `Views/Student/Lesson.cshtml`, `Views/Academic/Course.cshtml`, `Views/Student/Book.cshtml`, `Views/Teacher/Books.cshtml`, `Views/Student/Assignment.cshtml`, `Views/Teacher/Submissions.cshtml`, `Views/Home/Index.cshtml`, `Views/Admin/Index.cshtml`, `Views/User/Details.cshtml`, `Views/User/Index.cshtml`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/StoredXssIntegrationTestRunner.cs`
- **Verification:** `StoredXss_Passes`, `CourseIntegration_Passes`, `StudentLearningAssessment_Passes`.

### `TASK-P0-04`: Enforce Telegram 2FA on Google OAuth & Gate `SeedData` Password Resets — **[COMPLETED 2026-11-27]**
- **Description:** Rewrote `AccountController.ExternalLogin` and `ExternalLoginCallback` to delegate to `IAuthService.InitiateExternalTwoFactorLoginAsync`: resolve local users strictly via `UserManager.FindByLoginAsync`, reject unassociated Google accounts without auto-creation or silent email linking, enforce `IsActive`, `IsLockedOutAsync`, `CanSignInAsync`, and linked Telegram verification, prevent replay via `AubExternalNonce`, and require `VerifyTelegram` OTP before issuing cookies. Restricted `SeedData.InitializeAsync` to empty user stores in Development/`Testing`.
- **Affected files:** `Services/Interfaces/IAuthService.cs`, `Services/Implementations/AuthService.cs`, `Controllers/AccountController.cs`, `Views/Account/Login.cshtml`, `Data/SeedData.cs`, `Program.cs`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/GoogleOAuth2FaIntegrationTestRunner.cs`
- **Verification:** `GoogleOAuth2Fa_Passes`.

### `TASK-P0-05`: Registration & Telegram Link Status Security Hardening — **[COMPLETED 2026-11-27]**
- **Description:** Updated `AccountController.Register` to create the student (`IsTelegramVerified = false`, `TelegramChatId = null`, Student role only), issue a `TimeLimitedDataProtector`-protected `AUB_PendingVerification` cookie, and redirect to `LinkTelegram`. Hardened `CheckTelegramLinkStatus` (`401` on missing/expired/mismatched state), made `TelegramService.ProcessLinkTokenAsync` atomic and non-overwriting, restricted `TelegramPollingService` to private chats, and ensured `AuthService` fails closed when Telegram delivery fails.
- **Affected files:** `Controllers/AccountController.cs`, `Services/Implementations/AuthService.cs`, `Services/Implementations/TelegramService.cs`, `Services/Implementations/TelegramPollingService.cs`, `Views/Account/Register.cshtml`, `Views/Account/LinkTelegram.cshtml`, `Views/Account/VerifyTelegram.cshtml`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/RegistrationTelegramSecurityTestRunner.cs`
- **Verification:** `RegistrationTelegramSecurity_Passes`, `RegistrationTelegram_Passes`.

### `TASK-P0-06`: Upgrade NuGet `System.Security.Cryptography.Pkcs` to Resolve NU1902/NU1903 — **[COMPLETED 2026-11-27]**
- **Description:** Pinned `<PackageReference Include="System.Security.Cryptography.Pkcs" Version="10.0.15" />` in `AUBDigitalAcademy.csproj`, resolving transitive `NU1902`/`NU1903` advisories from `Microsoft.Data.SqlClient`.
- **Affected files:** `AUBDigitalAcademy.csproj`
- **Verification:** `dotnet list AUBDigitalAcademy.csproj package --vulnerable --include-transitive` reports zero vulnerable packages; `dotnet build` succeeds with 0 warnings/errors.

---

## Phase 2: P1 — Core Functionality & Broken Workflows

### `TASK-P1-01`: Fix All Broken Navigation Links & Dead Routes Across Portals — **[COMPLETED 2026-11-27]**
- **Description:**
  1. Fixed `Views/Account/Login.cshtml` "Activate Your Account" link to `asp-controller="Account" asp-action="Register"`.
  2. Added `[Route("Teacher/Courses/Details/{id:int}")]` route alias on `TeacherController.CourseDetails` alongside `/Teacher/CourseDetails/{id:int?}`.
  3. Updated `_Layout.cshtml` Teacher sidebar to route to `/Teacher/Assignments`, `/Teacher/Quizzes`, and `/Teacher/Books`.
  4. Fixed `_Layout.cshtml` breadcrumb using `@dashboardArea` so TAs resolve to `/Teacher/Dashboard` instead of `/Assistance/Dashboard`.
  5. Scoped topbar `Ctrl+K` global search (`#globalSearchInput`) to Admins in `_Layout.cshtml` and read `data-search-url` in `wwwroot/js/site.js`.
  6. Added "Manage Curriculum" button in `Views/Teacher/CourseDetails.cshtml` and role-aware "Back to Courses" link (`/Academic/Course` vs `/Teacher/Courses`) in `Views/Academic/Curriculum.cshtml`.
- **Affected files:** `Views/Account/Login.cshtml`, `Controllers/TeacherController.cs`, `Views/Shared/_Layout.cshtml`, `wwwroot/js/site.js`, `Views/Teacher/CourseDetails.cshtml`, `Views/Academic/Curriculum.cshtml`
- **Verification:** `NavigationPhase1_Passes`, `NavigationPhase2_Passes`, `TeacherPortal_Passes`, `HttpEndpointSecurityTests`.

### `TASK-P1-02`: Implement Secure Google Account Linking, Unlinking & Profile Security — **[COMPLETED 2026-11-27]**
- **Description:** Implemented self-service `/Profile` and Google linking/unlinking in `Controllers/SettingsController.cs` backed by `IGoogleAuthService` / `GoogleAuthService` and `ITelegramService.SendGoogleSecurityOtpAsync`. Enforced mandatory Telegram step-up OTP (`GLK:` / `GUL:`), purpose-bound nonces, local-password check before unlinking, `SecurityStamp` rotation, `TelegramStepUpPolicy` rate limiting, and fixed `Admin/Settings.cshtml` dead `/User/Profile` link.
- **Affected files:** `Controllers/SettingsController.cs`, `Services/Interfaces/IGoogleAuthService.cs`, `Services/Implementations/GoogleAuthService.cs`, `Models/ViewModels/ProfileSecurityViewModel.cs`, `Views/Settings/Profile.cshtml`, `Views/Admin/Settings.cshtml`, `Program.cs`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/GoogleAccountLinkingSecurityTestRunner.cs`
- **Verification:** `GoogleAccountLinkingSecurity_Passes`.

### `TASK-P1-03`: Implement Self-Service Password Reset via Telegram 2FA — **[COMPLETED 2026-11-27]**
- **Description:** Replaced `AccountController.ForgotPassword` / `ResetPassword` stubs and hardened `Api/AuthController.ForgotPassword` with `RST:`-isolated Telegram OTP password recovery, `AUB_PendingPasswordReset` protected cookie, 15-minute `DataProtectionTokenProviderOptions.TokenLifespan`, `SecurityStamp` validation across cookies & `/api/*` Bearer JWTs, and `PasswordResetPolicy` rate limiting.
- **Affected files:** `Program.cs`, `Services/Implementations/AuthService.cs`, `Services/Implementations/TelegramService.cs`, `Controllers/AccountController.cs`, `Controllers/Api/AuthController.cs`, `Models/ViewModels/ForgotPasswordViewModel.cs`, `Models/ViewModels/ResetPasswordViewModel.cs`, `Views/Account/ForgotPassword.cshtml`, `Views/Account/ResetPassword.cshtml`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/PasswordResetSecurityTestRunner.cs`
- **Verification:** `PasswordResetSecurity_Passes`.

### `TASK-P1-04`: Fix Progress Calculation Inflation, Draft Quiz Exposure & Teacher Grading/KPI Bugs — **[COMPLETED 2026-11-27]**
- **Description:** Filtered `CourseProgresses` and `CourseItems` denominators by `ItemType.Lesson` (clamped at 100%) while preserving Book completion indicators; enforced `Quiz.IsPublished` in student curriculum/player/submission routes; added `allowAdminPreview` read-only bypass; included `IsLatest && (Submitted || Late)` in `PendingReviewsCount`; filtered `GetTeacherGradesAsync` to latest graded assignments and best quiz score; added `CleanupSavedFilesAsync` rollback in `SubmitAssignmentAsync`; and enforced `IsDeleted` checks on student/teacher file downloads.
- **Affected files:** `Services/Implementations/CurriculumService.cs`, `Services/Implementations/TeacherService.cs`, `Services/Implementations/AssignmentStorageService.cs`, `Services/Implementations/UserService.cs`, `Controllers/StudentController.cs`, `Controllers/TeacherController.cs`, `Controllers/AdminController.cs`, `FINAL_TASK_P1_04_SECURITY_AUDIT.md`
- **Verification:** `StudentProgress_Passes`, `QuizIntegration_Passes`, `TeacherPortal_Passes`, `StudentLearningAssessment_Passes`.

### `TASK-P1-05`: Wire Edit Question UI, Server-Side Quiz Time Limit & Essay Grading — **[COMPLETED 2026-11-28 / Expanded 2026-12-03]**
- **Description:** Wired the Edit Question modal in `Views/Academic/QuizQuestions.cshtml` to `AcademicController.GetQuestionJson` and `EditQuestion`. Added persistent `QuizAttempts` + `QuizAttemptAnswers` tables (`AddServerSideQuizAttemptTiming` migration), DB-backed UTC `DeadlineUtc` + 30s grace, pre-deadline draft auto-save, atomic submission claim, hardened PRG submission, and monotonic countdown UI. Later expanded (`AddEssayQuizSupport` migration, 2026-12-03) with full `QuestionType.Essay` authoring, student essay responses, and manual faculty scoring/feedback (`TeacherController.QuizSubmissions` / `GradeQuizSubmission`).
- **Affected files:** `Views/Academic/QuizQuestions.cshtml`, `Models/QuizAttempt.cs`, `Models/QuizAttemptAnswer.cs`, `Models/QuizSubmission.cs`, `Models/QuizSubmissionAnswer.cs`, `Data/Migrations/20261128064207_AddServerSideQuizAttemptTiming.cs`, `Data/Migrations/20261202175143_AddEssayQuizSupport.cs`, `Services/Implementations/QuizService.cs`, `Services/Implementations/TeacherService.cs`, `Controllers/StudentController.cs`, `Controllers/TeacherController.cs`, `Views/Student/Quiz.cshtml`, `Views/Teacher/QuizSubmissions.cshtml`, `tests/AUBDigitalAcademy.Tests/EssayQuizTests.cs`
- **Verification:** `QuizIntegration_Passes`, `EssayQuizTests`.

---

## Phase 3: P2 — Missing Features & Incomplete Modules

### `TASK-P2-01`: Academic Lookup CRUD (Categories, Majors, Semesters) — **[COMPLETED 2026-11-27]**
- **Description:** Implemented Admin-only CRUD endpoints in `AcademicController` (backed by `IAcademicLookupService` / `AcademicLookupService`) and replaced stub views in `Views/Academic/{Category,Major,Semester}.cshtml` with live management UI, unique code validation, active semester toggling (`SetCurrentSemester`), and safe-delete checks when courses reference a Category, Major, or Semester.
- **Affected files:** `Controllers/AcademicController.cs`, `Services/Interfaces/IAcademicLookupService.cs`, `Services/Implementations/AcademicLookupService.cs`, `Views/Academic/Category.cshtml`, `Views/Academic/Major.cshtml`, `Views/Academic/Semester.cshtml`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/AcademicLookupTestRunner.cs`
- **Verification:** `AcademicLookup_Passes`.

### `TASK-P2-02`: Phase 5A — Video Watch Tracking (`>=90%` Anti-Seek & Resume) & Device Media Uploads — **[COMPLETED 2026-11-27 / Hardened 2026-11-30]**
- **Description:** Added `VideoLessonProgress` entity (`AddVideoLessonProgress` migration), interval-merging anti-seek tracking, playback heartbeat API (`StudentController.VideoHeartbeat`), resume position persistence, and gated `CompleteLesson` with warning popup if `< 90%` watched. Added `VideoStorageService` (device-only `.mp4`/`.webm`/`.ogg` up to 500 MB with magic-byte validation and `/Student/Video/{fileName}` range streaming) and `BookStorageService` (PDF-only `.pdf` up to 50 MB with `/Student/BookFile/{fileName}.pdf` streaming), removing external video/book URL inputs.
- **Affected files:** `Models/VideoLessonProgress.cs`, `Data/Migrations/20261127052138_AddVideoLessonProgress.cs`, `Services/Implementations/VideoStorageService.cs`, `Services/Implementations/BookStorageService.cs`, `Services/Implementations/StudentLearningService.cs`, `Controllers/AcademicController.cs`, `Controllers/StudentController.cs`, `Views/Academic/Curriculum.cshtml`, `Views/Student/Lesson.cshtml`, `Views/Student/Book.cshtml`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/VideoWatchTrackingTestRunner.cs`
- **Verification:** `VideoWatchTracking_Passes`, `StudentLearningAssessment_Passes`, `StoredXss_Passes`.

### `TASK-P2-03`: Phase 5A — Course Access Modes (`Free` vs `Sequential`) & Multi-Prerequisites — **[COMPLETED 2026-11-27]**
- **Description:** Added `CourseAccessMode` (`Free = 0`, `Sequential = 1`) on `Course` and `CourseItemPrerequisite` join table (`AddCourseAccessModeAndPrerequisites` migration) supporting multiple prerequisites per item. Enforced prerequisites server-side across `StudentController` routes while retaining progress when switching modes.
- **Affected files:** `Models/Course.cs`, `Models/CourseItemPrerequisite.cs`, `Models/Enums/CourseAccessMode.cs`, `Data/Migrations/20261127132930_AddCourseAccessModeAndPrerequisites.cs`, `Controllers/AcademicController.cs`, `Controllers/StudentController.cs`, `Views/Academic/Curriculum.cshtml`, `Views/Student/*`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/CourseAccessModePrerequisitesTestRunner.cs`
- **Verification:** `CourseAccessModePrerequisites_Passes`.

### `TASK-P2-04`: Phase 5A — Student & Faculty Video Progress Dashboards — **[COMPLETED 2026-11-27]**
- **Description:** Updated `Student/Dashboard` (including dynamic `CurrentTermName` from the current `Semester`) and `Teacher/CourseDetails` (`StudentVideoProgress` drilldown) to display `Completed video lessons / Total video lessons`, progress percentage, `LastActivityAt`, and per-lesson detail scoped strictly by role and course assignment.
- **Affected files:** `Services/Implementations/StudentLearningService.cs`, `Services/Implementations/TeacherService.cs`, `Controllers/StudentController.cs`, `Controllers/TeacherController.cs`, `Views/Student/Dashboard.cshtml`, `Views/Teacher/CourseDetails.cshtml`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/VideoWatchTrackingTestRunner.cs`
- **Verification:** `VideoWatchTracking_Passes`.

### `TASK-P2-05`: Phase 5B — Lesson Discussions & Moderation — **[COMPLETED 2026-11-27]**
- **Description:** Added `LessonDiscussionThread` and `LessonDiscussionReply` (`AddLessonDiscussionsAndModeration` migration), `IDiscussionService` / `DiscussionService`, `DiscussionController`, XSS-sanitized Open Peer Discussion Q&A feed under lessons (`Views/Student/Lesson.cshtml`), and faculty moderation controls (instructor reply badge, pin/unpin, mark answered, soft-delete with reason).
- **Affected files:** `Models/LessonDiscussionThread.cs`, `Models/LessonDiscussionReply.cs`, `Data/Migrations/20261127135413_AddLessonDiscussionsAndModeration.cs`, `Services/Implementations/DiscussionService.cs`, `Controllers/DiscussionController.cs`, `Views/Student/Lesson.cshtml`, `Views/Teacher/CourseDetails.cshtml`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/LessonDiscussionsIntegrationTestRunner.cs`
- **Verification:** `LessonDiscussions_Passes`.

### `TASK-P2-06`: Phase 5C — In-App Notification Center & Announcements — **[COMPLETED 2026-11-28]**
- **Description:** Added `Announcement` (Global & Course) and `Notification` (`AddNotificationsAndAnnouncements` migration), `INotificationService` / `NotificationService`, `NotificationController`, live unread counter bell in `_Layout.cshtml`, `/Notifications` and `/Announcements` views, "Post Announcement" modal in `Teacher/CourseDetails.cshtml`, and automated triggers for discussion replies, new lessons, announcements, grades, and 100% course video milestones.
- **Affected files:** `Models/Announcement.cs`, `Models/Notification.cs`, `Data/Migrations/20261128054626_AddNotificationsAndAnnouncements.cs`, `Services/Implementations/NotificationService.cs`, `Controllers/NotificationController.cs`, `Views/Shared/_Layout.cshtml`, `wwwroot/js/site.js`, `Views/Notification/Index.cshtml`, `Views/Notification/Announcements.cshtml`, `Views/Teacher/CourseDetails.cshtml`, `tests/AUBDigitalAcademy.Tests/LegacyRunners/NotificationAnnouncementIntegrationTestRunner.cs`
- **Verification:** `NotificationAnnouncement_Passes`.

### `TASK-P2-07`: Phase 6 — Admin Login History, Real Reports, System Lookups & Operations Modules — **[COMPLETED 2026-12-03]**
- **Description:**
  1. Added `LoginHistory` entity (`AddLoginHistory` migration, `SetNull` FK) and recorded Web, API, Google OAuth, and Telegram 2FA login events in `AuthService`/`AccountController`/`Api/AuthController`, exposed via paginated `/Admin/LoginHistory`.
  2. Implemented live `/Admin/Reports` (enrollments, video completion, quiz pass rates, graded assignments, semester/major filters) + CSV export (`/Admin/ExportReportsCsv`).
  3. Implemented persisted `SystemSetting` configuration plus `ItemTypes` and `ViewAnswerType` lookup management under `/Admin/Settings`.
  4. Implemented full DB-backed Admin operations modules (`AddAdminOperationsModules` migration, `IAdminOperationsService` / `AdminOperationsService`) for `/Admin/Schedule` (`CourseSchedule`), `/Admin/Payments` (`PaymentTransaction` + server-backed `/Admin/SearchStudents` + invoice reconciliation), `/Admin/Invoices` (`StudentInvoice` + semester batch generation), and `/Admin/Payroll` (`PayrollRecord` + monthly batch generation).
  5. Implemented **Final Course Grades & Official Transcripts** (`FinalGrade` entity, `AddFinalGrades` migration, `IFinalGradeService` / `FinalGradeService`) across `/Admin/FinalGrades` (+ `/Admin/ExportFinalGradesCsv`), `/Teacher/FinalGrades/{courseId?}` (unweighted draft calculation, `CanGrade` enforcement, `IsPublished` release gating, `GradeReleased` notifications), and `/Student/Transcript` (released-only printable view, 50% Pass/Fail, raw score/percentage, zero letter grades or GPA).
- **Affected files:** `Models/LoginHistory.cs`, `Models/CourseSchedule.cs`, `Models/StudentInvoice.cs`, `Models/PaymentTransaction.cs`, `Models/PayrollRecord.cs`, `Models/SystemSetting.cs`, `Models/FinalGrade.cs`, `Models/Enums/AdminOperationsEnums.cs`, `Data/Migrations/20261202180634_AddLoginHistory.cs`, `Data/Migrations/20261202182153_AddAdminOperationsModules.cs`, `Data/Migrations/20261202201518_AddFinalGrades.cs`, `Services/Implementations/AdminService.cs`, `Services/Implementations/AdminOperationsService.cs`, `Services/Implementations/FinalGradeService.cs`, `Controllers/{Admin,Teacher,Student}Controller.cs`, `Views/Admin/{LoginHistory,Reports,Settings,Schedule,Payments,Invoices,Payroll,FinalGrades}.cshtml`, `Views/Teacher/FinalGrades.cshtml`, `Views/Student/Transcript.cshtml`, `tests/AUBDigitalAcademy.Tests/{LoginHistoryTests,AdminOperationsTests,FinalGradesTests}.cs`
- **Verification:** `LoginHistoryTests`, `AdminOperationsTests`, `FinalGradesTests`.

---

## Phase 4: P3 — UI/UX Improvements & Performance Optimization

### `TASK-P3-01`: Eliminate N+1 Queries & Over-Fetching in Admin/Enrollment/User Views — **[COMPLETED 2026-12-03]**
- **Description:** Added batched `GetActiveCourseIdsForStudentAsync` and `GetActiveStudentIdsForCourseAsync` in `EnrollmentService` to replace loop-based N+1 checks in `EnrollmentController.Index` and `CourseStudents`. Extracted SQL-side projections into `AdminService` and `UserService` to avoid loading full entity graphs into memory.
- **Affected files:** `Controllers/EnrollmentController.cs`, `Services/Interfaces/IEnrollmentService.cs`, `Services/Implementations/EnrollmentService.cs`, `Services/Implementations/AdminService.cs`, `Services/Implementations/UserService.cs`, `tests/AUBDigitalAcademy.Tests/PerformanceAndDecompositionTests.cs`
- **Verification:** `PerformanceAndDecompositionTests`, `EnrollmentBackend_Passes`, `EnrollmentUiIntegration_Passes`.

### `TASK-P3-02`: Add Server-Side Pagination & Dark-Mode/Accessibility Polish — **[COMPLETED 2026-12-03]**
- **Description:** Added `PagedResult<T>`, `PaginationViewModel`, and `Views/Shared/_PaginationPartial.cshtml` across `UserController.Index`, `AcademicController.Course`, `AdminController.Files`, `AdminController.Payments`, `AdminController.Invoices`, `AdminController.Payroll`, `AdminController.LoginHistory`, and `TeacherController.Grades` (default `pageSize = 20`). Fixed dark-mode contrast and UTF-8 styling across role views.
- **Affected files:** `Models/ViewModels/PagedResult.cs`, `Models/ViewModels/PaginationViewModel.cs`, `Views/Shared/_PaginationPartial.cshtml`, `Controllers/{User,Academic,Admin,Teacher}Controller.cs`, `Views/*`
- **Verification:** `PerformanceAndDecompositionTests`, `AdminOperationsTests`, `LoginHistoryTests`.

---

## Phase 5: P4 — Refactoring & Technical Debt

### `TASK-P4-01`: Extract Dedicated xUnit Test Project & Add HTTP Controller Security Tests — **[COMPLETED 2026-12-03]**
- **Description:** Created `tests/AUBDigitalAcademy.Tests` (`AUBDigitalAcademy.slnx`) using `TestWebApplicationFactory` (`WebApplicationFactory<Program>`), `TestDatabaseGuard`, `TestDatabaseInitializer`, and `TestAuthHandler`. Added full HTTP pipeline tests (`HttpEndpointSecurityTests`, `AdminOperationsTests`, `EssayQuizTests`, `FinalGradesTests`, `LoginHistoryTests`, `PerformanceAndDecompositionTests`) and migrated all 33 integration runners (25 wired + 8 previously unwired) out of `Data/` into `tests/AUBDigitalAcademy.Tests/LegacyRunners/`.
- **Affected files:** `AUBDigitalAcademy.slnx`, `AUBDigitalAcademy.csproj`, `Program.cs`, `tests/AUBDigitalAcademy.Tests/**`
- **Verification:** `dotnet test AUBDigitalAcademy.slnx --no-build` — **64/64 PASSED**.

### `TASK-P4-02`: Decompose `AcademicController` & `CurriculumService` and Remove Dead Files — **[COMPLETED 2026-12-03]**
- **Description:**
  1. Decomposed `CurriculumService` into focused services (`ICurriculumAuthoringService`, `IQuizService`, `IAssignmentService`, `IStudentLearningService`, `IGradebookService`) while keeping `CurriculumService` as a thin backward-compatible facade.
  2. Extracted `IAcademicLookupService`, `IAdminService`, and `IAdminOperationsService` to remove direct `_context` heavy queries from `AcademicController` and `AdminController`.
  3. Added explicit `User` FK/navigation (`DeleteBehavior.Restrict`) on `CourseProgress.StudentId` (`AddCourseProgressStudentForeignKey` migration).
  4. Removed unused dead files (`Data/DbInitializer.cs`, `Models/Role.cs`, `Views/Academic/{Chapter,CourseItem}.cshtml`, `Views/Settings/ChangePassword.cshtml`, `wwwroot/css/login.css`, and unused `wwwroot/js/components/*`).
- **Affected files:** `Services/Interfaces/*`, `Services/Implementations/*`, `Controllers/{Academic,Admin}Controller.cs`, `Models/CourseProgress.cs`, `Data/ApplicationDbContext.cs`, `Data/Migrations/20261202151135_AddCourseProgressStudentForeignKey.cs`, `tests/AUBDigitalAcademy.Tests/PerformanceAndDecompositionTests.cs`
- **Verification:** `PerformanceAndDecompositionTests` (`DecomposedCurriculumAndAdminServices_AreRegisteredAndResolvableFromDi`, `ApplicationDbContext_DefinesExplicitRestrictForeignKeyOnCourseProgressStudent`), full 64/64 `dotnet test` suite green.

---

## Remaining Future / Production Considerations (Deferred for Local Dev)

- **Distributed Multi-Instance State:** Replace single-process in-memory nonce/lock/rate-limit stores and coordinate `TelegramPollingService` before horizontal multi-instance deployment.
