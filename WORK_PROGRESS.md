# AUB Digital Academy — Codebase Audit & Work Progress

> **Last Verified:** 2026-12-03  
> **Reference Specification:** [`docs/project.md`](./docs/project.md)  
> **Deliverables & Guides:** [`README.md`](./README.md) | [`docs/FEATURE_STATUS.md`](./docs/FEATURE_STATUS.md) | [`docs/DEVELOPMENT_ROADMAP.md`](./docs/DEVELOPMENT_ROADMAP.md) | [`docs/FULL_PROJECT_AUDIT.md`](./docs/FULL_PROJECT_AUDIT.md)

---

## 1. Verified Project Health & Build/Test Status

- **Build (`dotnet build AUBDigitalAcademy.slnx --no-restore`):** **0 Errors, 0 Warnings** (`NU1902`/`NU1903` resolved by pinning `System.Security.Cryptography.Pkcs` `10.0.15`; `dotnet list AUBDigitalAcademy.csproj package --vulnerable --include-transitive` reports zero vulnerable packages).
- **EF Core Migrations:** All **15 SQL Server migrations** are applied cleanly against SQL Server with zero pending migrations:
  1. `20261124185257_InitialSqlServerCreate`
  2. `20261124205150_AddCourseAssistantJoinTable`
  3. `20261124222031_Phase4_StudentLearningAssessmentWorkflow`
  4. `20261125081514_Phase4_FinalRelationalAttachmentsAndQuizSecurity`
  5. `20261127052138_AddVideoLessonProgress`
  6. `20261127132930_AddCourseAccessModeAndPrerequisites`
  7. `20261127135413_AddLessonDiscussionsAndModeration`
  8. `20261128054626_AddNotificationsAndAnnouncements`
  9. `20261128064207_AddServerSideQuizAttemptTiming`
  10. `20261202151135_AddCourseProgressStudentForeignKey`
  11. `20261202175143_AddEssayQuizSupport`
  12. `20261202180634_AddLoginHistory`
  13. `20261202182153_AddAdminOperationsModules`
  14. `20261202201518_AddFinalGrades`
  15. `20261202205905_AddStudentTranscriptProfileFields`
- **Test Suite (`dotnet test AUBDigitalAcademy.slnx -c Release --no-build` — Verified 2026-12-03):**
  - **67/67 PASSED** (0 Failed, 0 Skipped) in `tests/AUBDigitalAcademy.Tests` using `TestWebApplicationFactory` against isolated `AUBDigitalAcademy_Test` (`TestDatabaseGuard` + `TestDatabaseInitializer`):
    - **`Security/HttpEndpointSecurityTests`**: Full HTTP pipeline verification of `[Authorize]`, role boundaries, login page validation script ordering, and security controls.
    - **`AdminOperationsTests`**: Admin-only authorization and end-to-end workflows for Schedule, Payments, Invoices, Payroll, Reports + CSV export, and Settings/Lookups.
    - **`EssayQuizTests`**: End-to-end `QuestionType.Essay` authoring, quiz draft auto-save, expiry handling, and manual faculty grading (`TeacherController.QuizSubmissions` / `GradeQuizSubmission`).
    - **`FinalGradesTests`**: End-to-end `FinalGrade` authorization boundaries, cross-teacher IDOR rejection, TA `CanGrade` enforcement, unweighted draft calculation, `IsPublished` transcript gating, `GradeReleased` notifications, and Admin CSV export.
    - **`PdfReportsTests`**: Verifies role authorization and valid `%PDF-` server-side `QuestPDF` generation for Executive Dashboard (`/Admin/ExportDashboardPdf`), Reports & Analytics (`/Admin/ExportReportsPdf`), and Official Transcripts (`/Student/ExportTranscriptPdf`, `/Admin/ExportStudentTranscriptPdf/{studentId}`).
    - **`LoginHistoryTests`**: Web & API failed/successful login auditing (`LoginHistory` with `SetNull` FK) and Admin audit filtering.
    - **`PerformanceAndDecompositionTests`**: DI resolution for decomposed curriculum/admin/lookup services, `CourseProgress.StudentId` restrict FK, and batched N+1-free enrollment learning activity queries.
    - **`LegacyRunnerTests` (33/33 suites):** All 25 previously wired runners plus all 8 previously unwired integration runners (`CourseCreation`, `CourseDelete`, `CurriculumEndToEnd`, `LessonCrud`, `ModuleCrud`, `ModuleUiIntegration`, `StudentFlowIntegration`, `StudentPlayerIntegration`) migrated out of the web assembly into `tests/AUBDigitalAcademy.Tests/LegacyRunners/`.
  - **Live Bot CLI Probes (`Program.cs`):** `--test-telegram-bot` and `--test-telegram-polling` remain available on the main app for live `@AUBLinkBot` connectivity diagnostics.

---

## 2. Verified Completed Work Across Phases 1–6

### Phase 1 (`P0`) — Critical Security & Integrity (`TASK-P0-01` – `TASK-P0-06`) — **COMPLETED**
- **`TASK-P0-01` API JWT Auth 2FA & Secret Hardening:** Shared `AuthService` enforces lockout, active status, linked Telegram verification, OTP dispatch + single-use verification (`POST /api/Auth/verify-2fa`), and configured `Jwt:Secret` (>= 32 bytes, fail-closed when unconfigured).
- **`TASK-P0-02` Telegram Bot Token & OTP Log Redaction:** Custom `TelegramHttpClientLogger` + `TelegramLogSanitizer` + `RedactedTelegramException` eliminate raw bot token URLs, JWTs, link secrets, and plaintext OTPs from logs across all environments.
- **`TASK-P0-03` Stored XSS Allowlist Sanitization:** Added `IHtmlSanitizationService` (`Ganss.Xss.HtmlSanitizer` `11.0.26`) on write/read/render boundaries for lessons, resource URLs, and safe DOM rendering (`document.createElement` / `textContent`) in `Views/Academic/Course.cshtml`.
- **`TASK-P0-04` Google OAuth 2FA & Safe `SeedData`:** `AccountController.ExternalLoginCallback` requires associated local accounts (`FindByLoginAsync`), single-use `AubExternalNonce`, and Telegram 2FA before cookie issuance; `SeedData` only seeds empty Dev/Test stores without overwriting existing accounts.
- **`TASK-P0-05` Registration & Telegram Link Security:** Student registration routes through `LinkTelegram` with revocable `AUB_PendingVerification` cookie; `TelegramService.ProcessLinkTokenAsync` uses serializable transactions + atomic token claims without overwriting existing `TelegramChatId`s; `TelegramPollingService` enforces private chats only.
- **`TASK-P0-06` NuGet Vulnerability Remediation:** Pinned `System.Security.Cryptography.Pkcs` `10.0.15` in `AUBDigitalAcademy.csproj`, eliminating `NU1902`/`NU1903` advisories.

### Phase 2 (`P1`) — Core Workflows, Navigation & Assessment Accuracy (`TASK-P1-01` – `TASK-P1-05`) — **COMPLETED**
- **`TASK-P1-01` Broken Navigation Links & Dead Routes:** Fixed `Login.cshtml` "Activate Your Account" link (`/Account/Register`), `TeacherService.ManageUrl` route alias (`/Teacher/Courses/Details/{id}` and `/Teacher/CourseDetails/{id}`), `_Layout.cshtml` Teacher sidebar links (`Assignments`, `Quizzes`, `Books`) and TA breadcrumb (`/Teacher/Dashboard`), Admin-only `Ctrl+K` global search (`data-search-url`), `CourseDetails.cshtml` "Manage Curriculum" button, and role-aware `Curriculum.cshtml` "Back to Courses" link.
- **`TASK-P1-02` Secure Google Account Linking, Unlinking & `/Profile`:** Implemented `SettingsController` (`/Profile`, `/Settings/Profile`) and `GoogleAuthService` with mandatory Telegram step-up OTP (`GLK:` / `GUL:`), purpose-bound nonces, local-password check before unlinking, `SecurityStamp` rotation, and `TelegramStepUpPolicy` rate limiting.
- **`TASK-P1-03` Self-Service Password Reset via Telegram 2FA:** Implemented `RST:`-isolated Telegram OTP password recovery across Web & API (`AccountController` / `Api/AuthController` / `AuthService`), `AUB_PendingPasswordReset` protected cookie, 15-minute reset token lifespan, `SecurityStamp` validation across cookies & `/api/*` Bearer JWTs, and `PasswordResetPolicy` rate limiting.
- **`TASK-P1-04` Progress Calculation, Draft Quiz Security & Teacher KPI/Gradebook Fixes:** Filtered `CourseProgresses` counts strictly by `ItemType.Lesson` (clamped at 100%), enforced `Quiz.IsPublished`, added read-only `allowAdminPreview` support, fixed `PendingReviewsCount` to count latest `Submitted` + `Late` attempts, updated `GetTeacherGradesAsync` to show latest graded assignment and highest quiz score, added upload rollback cleanup on batch validation failure, and enforced `IsDeleted` checks on student/teacher download routes. *(Also see [`FINAL_TASK_P1_04_SECURITY_AUDIT.md`](./FINAL_TASK_P1_04_SECURITY_AUDIT.md)).*
- **`TASK-P1-05` Edit Question UI & Server-Side Quiz Timing:** Wired Edit Question modal in `Views/Academic/QuizQuestions.cshtml` and implemented DB-persisted `QuizAttempts` + `QuizAttemptAnswers` (`StartedAtUtc`, `DeadlineUtc`, 30s grace, pre-deadline draft auto-save, atomic submission claim, hardened PRG submission, and monotonic UI countdown with expiration lock).

### Phase 3 (`P2`) — Academic Lookups, Phase 5 LMS & Phase 6 Admin/Essay Modules — **COMPLETED**
- **`TASK-P2-01` Academic Lookup CRUD:** Implemented Admin-only CRUD for Categories, Majors, and Semesters (`AcademicController`, `AcademicLookupService`, `Views/Academic/{Category,Major,Semester}.cshtml`) with unique code validation and safe-delete checks.
- **Curriculum Device Uploads (Videos & PDF-Only Books):** Added `VideoStorageService` (`.mp4`, `.webm`, `.ogg` up to 500 MB with magic-byte validation and `/Student/Video/{fileName}` range streaming) and `BookStorageService` (PDF-only `.pdf` up to 50 MB with `%PDF` validation and `/Student/BookFile/{fileName}.pdf` streaming), removing external lesson video/book URL inputs.
- **`TASK-P2-02` Video Watch Tracking (`>=90%` Anti-Seek & Resume):** Added `VideoLessonProgress` entity, anti-seek watched-interval merging, playback heartbeat API, resume position persistence, and gated `CompleteLesson` with warning popup when `< 90%` watched.
- **`TASK-P2-03` Course Access Modes & Multi-Prerequisites:** Added `CourseAccessMode` (`Free` vs `Sequential`) and `CourseItemPrerequisite` multi-prerequisite enforcement across `StudentController` routes and curriculum views while preserving existing progress across mode toggles.
- **`TASK-P2-04` Student & Faculty Video Progress Dashboards:** Updated `Student/Dashboard` (including dynamic `CurrentTermName` from active `Semester`) and `Teacher/CourseDetails` (`StudentVideoProgress` drilldown) with `Completed video lessons / Total video lessons` metrics scoped by role/ownership.
- **`TASK-P2-05` Lesson Discussions & Moderation:** Added `LessonDiscussionThread` & `LessonDiscussionReply`, `DiscussionService`, `DiscussionController`, XSS-sanitized Open Peer Discussion Q&A feed under lessons, and faculty moderation controls (pin, mark answered, instructor badge, soft-delete with reason).
- **`TASK-P2-06` In-App Notification Center & Announcements:** Added `Announcement` (Global & Course-scoped) & `Notification`, `NotificationService`, `NotificationController`, live navbar notification bell/badge, `/Notifications` and `/Announcements` pages, and automated triggers for discussion replies, new lessons, announcements, grades, and 100% course video milestones.
- **`TASK-P2-07` Admin Operations, Login History, Real Reports, Lookups & Essay Grading:**
  - **`LoginHistory` Audit (`/Admin/LoginHistory`):** Persists Web, API, Google OAuth, and Telegram 2FA login attempts (`SetNull` FK, IP, User-Agent, method, success/failure) with searchable/filterable paginated Admin audit view.
  - **Reports & Analytics (`/Admin/Reports`):** Live enrollment, video completion, quiz pass-rate, and graded assignment metrics with semester/major filters and CSV export (`/Admin/ExportReportsCsv`).
  - **System Settings & Lookups (`/Admin/Settings`):** Persisted `SystemSetting` configuration plus `ItemTypes` and `ViewAnswerType` lookup management.
  - **Schedule, Payments, Invoices & Payroll (`/Admin/{Schedule,Payments,Invoices,Payroll}`):** Full DB-backed modules via `AdminOperationsService` (`CourseSchedule`, `StudentInvoice`, `PaymentTransaction`, `PayrollRecord`), including semester invoice batch generation, monthly payroll batch generation, invoice reconciliation, and server-backed student search.
  - **Quiz Essay Grading (`QuestionType.Essay`):** Added Essay question authoring in `QuizQuestions.cshtml`, student essay draft auto-save/submission, and manual faculty scoring & feedback in `Teacher/QuizSubmissions.cshtml` (`QuizSubmissions` / `GradeQuizSubmission`).
  - **Final Course Grades & Standard A4 PDF Reports (`/Admin/FinalGrades`, `/Admin/StudentTranscript/{studentId}`, `/Teacher/FinalGrades`, `/Student/Transcript`):** Added `FinalGrade` entity (`AddFinalGrades` migration), `User.DateOfBirth` & `User.YearOfStudy` (`AddStudentTranscriptProfileFields` migration), `IFinalGradeService` / `FinalGradeService`, `IPdfReportService` / `PdfReportService` (`QuestPDF` `2026.9.2`), unweighted draft calculation, `CanGrade` TA enforcement, `IsPublished` transcript release gating, `GradeReleased` notifications, CSV export (`/Admin/ExportFinalGradesCsv`), and server-generated A4 PDF exports (no browser `window.print()`) for Executive Dashboard (`/Admin/ExportDashboardPdf`), Reports & Analytics (`/Admin/ExportReportsPdf`), and Official Transcripts (`/Student/ExportTranscriptPdf`, `/Admin/ExportStudentTranscriptPdf/{studentId}`) featuring AUB logo, gold/navy double borders, Honor Medal distinction & seal, student demographics (Name, ID, DOB, Year of Study, Major), and 50% Pass/Fail standing.

### Phase 4 & 5 (`P3` & `P4`) — Performance, Pagination, Decomposition & xUnit Suite — **COMPLETED**
- **`TASK-P3-01` N+1 & Over-Fetching Elimination:** Added batched `GetActiveCourseIdsForStudentAsync` and `GetActiveStudentIdsForCourseAsync` in `EnrollmentService`, plus SQL-side projections in `AdminService` and `UserService`.
- **`TASK-P3-02` Server-Side Pagination & Dark-Mode/UTF-8 Polish:** Added `PagedResult<T>`, `PaginationViewModel`, and `_PaginationPartial.cshtml` across `User/Index`, `Academic/Course`, `Admin/Files`, `Admin/FinalGrades`, `Admin/Payments`, `Admin/Invoices`, `Admin/Payroll`, `Admin/LoginHistory`, and `Teacher/Grades`, and fixed dark-mode contrast/UTF-8 styling.
- **`TASK-P4-01` Dedicated xUnit Test Project:** Created `tests/AUBDigitalAcademy.Tests` with `TestWebApplicationFactory`, `HttpEndpointSecurityTests`, feature integration tests, and all 33 migrated runners (`64/64` passing).
- **`TASK-P4-02` Service Decomposition & Dead File Cleanup:** Decomposed `CurriculumService` into focused `ICurriculumAuthoringService`, `IQuizService`, `IAssignmentService`, `IStudentLearningService`, and `IGradebookService` (keeping `ICurriculumService` as a backward-compatible facade), extracted `IAcademicLookupService`, `IAdminService`, `IAdminOperationsService`, and `IFinalGradeService`, added explicit `CourseProgress.StudentId` Restrict FK, and removed dead files (`Data/DbInitializer.cs`, `Models/Role.cs`, `Views/Academic/{Chapter,CourseItem}.cshtml`, `Views/Settings/ChangePassword.cshtml`, `wwwroot/css/login.css`, and unused `wwwroot/js/components/*`).

---

## 3. Future Scale Considerations (Deferred for Local Dev)

1. **Multi-Instance Horizontal Scaling:** Current in-memory nonce, per-user lock, and fixed-window rate limiter stores (`ConsumedExternalNonces`, `UserLinkLocks`, `AddRateLimiter`) plus `TelegramPollingService` (`getUpdates` long polling) target single-instance local/container deployments; distributed backing (e.g., Redis + webhook or leader lock for Telegram) is recommended before multi-instance production scaling.
2. **Host Staging/Production Hardening:** Configure production HTTPS certificates, restrict `AllowFrontend` CORS origins, strengthen password complexity if required by policy, and supply `JWT_SECRET` (>= 32 chars) and `TELEGRAM_BOT_TOKEN` via environment secrets.
