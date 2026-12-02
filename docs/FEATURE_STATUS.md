# AUB Digital Academy — Feature Status Matrix

> **Verified Against Source Code:** 2026-12-03  
> **Reference Specification:** [`docs/project.md`](./project.md)  
> **Test Verification:** `dotnet test AUBDigitalAcademy.slnx -c Release --no-build` (**66/66 PASSED**)  
> **Status Legend:**
> - **Implemented** — Functional end-to-end (UI + Controller + Service + DB)
> - **Partial** — Data/backend exists, or core works with bugs/missing sub-parts
> - **Broken Workflow** — Exists in code/UI but fails or skips critical logic
> - **UI-Backend Disconnect** — Implemented in backend or UI, not wired together
> - **Placeholder** — Static Razor view / stub class with no real backend logic
> - **Missing** — Not implemented yet

---

## 1. Public Portal & Shared Authentication

| Feature | Status | Evidence & Notes |
|---|---|---|
| Public Landing & Course Catalog (`/` / `Home/Index`) | **Implemented** | `HomeController.Index`, `Views/Home/Index.cshtml` displays real Categories, Majors, and Published Courses. |
| Cookie Login via University ID / Email (`Account/Login`) | **Implemented** | `AccountController.Login`, lockout + `IsActive` + mandatory Telegram 2FA + `LoginHistory` logging. |
| "Activate Your Account" Link on Login Page | **Implemented** | `Views/Account/Login.cshtml` links via Tag Helper (`asp-controller="Account" asp-action="Register"`) to `/Account/Register`. |
| Student Self-Registration (`Account/Register`) | **Implemented** | `AccountController.Register` creates Student (`IsTelegramVerified = false`, `TelegramChatId = null`, Student role only), sets revocable `AUB_PendingVerification` cookie, redirects to `LinkTelegram`, and requires bot linking + single-use Telegram OTP before `IsTelegramVerified = true` and sign-in (`TASK-P0-05`). |
| Telegram Account Linking (`@AUBLinkBot`, `/start link_`, `/link`) | **Implemented** | `TelegramService`, `TelegramPollingService`, `LinkTelegram.cshtml`, `CheckTelegramLinkStatus` (`401` without valid/non-expired/matching `AUB_PendingVerification` cookie, private-chat only, atomic single-use claim, no overwrite). |
| API JWT Login (`POST /api/Auth/login` & `/api/Auth/verify-2fa`) | **Implemented** | `Controllers/Api/AuthController.cs` + `AuthService` enforce lockout, `IsActive`, mandatory Telegram 2FA (`TwoFactorPending`), fail-closed `Jwt:Secret` (>= 32 bytes), `SecurityStamp` validation across `/api/*`, and `LoginHistory` audit (`TASK-P0-01`, `TASK-P1-03`). |
| Google OAuth SSO (`ExternalLoginCallback`) | **Implemented** | `AccountController` + `AuthService.InitiateExternalTwoFactorLoginAsync` resolve strictly via `FindByLoginAsync`, enforce `IsActive`/lockout/replay nonce, and mandate Telegram 2FA (`VerifyTelegram`) prior to cookie issuance (`TASK-P0-04`). |
| Forgot / Reset Password (`Account/ForgotPassword`, `ResetPassword`) | **Implemented** | Self-service Telegram OTP password recovery (`AccountController` + `AuthService` + `TelegramService.SendPasswordResetCodeAsync`), `RST:` challenge isolation, `AUB_PendingPasswordReset` protected cookie, 15-min token lifespan, `SecurityStamp` cookie/JWT invalidation, rate limiting, and enumeration-resistant Web & API responses (`TASK-P1-03`). |
| User Profile & Google Account Security (`/Profile`, `SettingsController`) | **Implemented** | `SettingsController`, `/Profile`, `/Settings/Profile`, `Views/Settings/Profile.cshtml`, `ProfileSecurityViewModel`. Full profile status, Telegram 2FA status, local password status, secure Google account linking and unlinking with mandatory Telegram step-up OTP (`GLK:` / `GUL:`), anti-takeover protections, rate limiting, and `SecurityStamp` rotation (`TASK-P1-02`). *(Password changes use `/Account/ForgotPassword` -> `/Account/ResetPassword`.)* |
| Topbar `Ctrl+K` Global Search & Notification Bell | **Implemented** | `Ctrl+K` global search in `_Layout.cshtml` is scoped to `Admin` and reads `data-search-url` (`/User`); live Phase 5C notification bell badge, unread dropdown, and mark-all-read work for all authenticated roles. |

---

## 2. Admin Features

| Feature | Status | Evidence & Notes |
|---|---|---|
| Executive Dashboard (`Admin/Index`, `ExportDashboardPdf`) | **Implemented** | Real KPIs, Major/Semester charts, recent enrollments, quizzes, activity feed, and standard A4 PDF report download (`/Admin/ExportDashboardPdf` via `QuestPDF`). |
| User Management CRUD, Roles, Status Toggle, Password Reset | **Implemented** | `UserController.cs`, `UserService.cs`, `Views/User/*` with role tabs, KPI cards, and server-side pagination. |
| Course Management (Create, Edit, Safe Delete) | **Implemented** | `AcademicController.cs`, `CourseService.cs`, `Views/Academic/Course.cshtml` with server-side pagination and safe DOM modal rendering. |
| TA Assignment & `CanGrade` Toggle (`CourseAssistants`) | **Implemented** | `AcademicController` (`[Authorize(Roles = "Admin")]`), `CanGrade` defaults to `false`. |
| Curriculum, Module, Lesson, PDF Book, Quiz, Assignment CRUD | **Implemented** | `AcademicController.cs`, `CurriculumAuthoringService.cs`, `QuizService.cs`, `AssignmentService.cs`, `Views/Academic/Curriculum.cshtml`; device-only `.mp4`/`.webm`/`.ogg` video uploads (`VideoStorageService`) and PDF-only book uploads (`BookStorageService`). |
| Quiz Question Add / Edit / Delete (incl. `QuestionType.Essay`) | **Implemented** | `AcademicController.{AddQuestion,GetQuestionJson,EditQuestion,DeleteQuestion}` + `Views/Academic/QuizQuestions.cshtml` with Add, Edit, and Delete modals for MCQ, True/False, and Essay questions. |
| Categories, Majors, Semesters CRUD | **Implemented** | `AcademicController` + `AcademicLookupService` + `Views/Academic/{Category,Major,Semester}.cshtml` with unique code validation, `SetCurrentSemester`, and safe-delete checks (`TASK-P2-01`). |
| Enrollment Management (Admin View & Course Roster) | **Implemented** | `EnrollmentController.cs`, `EnrollmentService.cs`, safe-unenroll blocking when learning activity exists, and batched N+1-free learning activity queries (`TASK-P3-01`). |
| File Management (Audit, Download, Soft-Delete, Restore) | **Implemented** | `AdminController.Files`, `SoftDeleteFile`, `RestoreFile`, `DownloadAttachment` (`Views/Admin/Files.cshtml`) with server-side pagination. |
| Login History Audit (`Admin/LoginHistory`) | **Implemented** | `LoginHistory` entity (`AddLoginHistory` migration), Web/API/OAuth/2FA audit logging, and searchable/filterable paginated `Views/Admin/LoginHistory.cshtml` (`LoginHistoryTests`). |
| Reports & Analytics (`Admin/Reports`, `ExportReportsPdf`) | **Implemented** | Live enrollment, video completion, quiz pass-rate, and graded assignment metrics with semester/major filters, CSV export (`/Admin/ExportReportsCsv`), and landscape A4 PDF report download (`/Admin/ExportReportsPdf`). |
| System Settings & Lookups (`Admin/Settings`) | **Implemented** | Persisted `SystemSetting` institutional configuration plus `ItemTypes` and `ViewAnswerType` lookup management (`Views/Admin/Settings.cshtml`, `AdminOperationsService`). |
| Schedule, Payments, Invoices, Payroll (`Admin/*`) | **Implemented** | Full DB-backed modules (`CourseSchedule`, `StudentInvoice`, `PaymentTransaction`, `PayrollRecord`) with batch generation, invoice reconciliation, server-backed student search (`/Admin/SearchStudents`), and pagination (`AdminOperationsTests`). |
| Global Announcements & Cross-Course Progress (Phase 5) | **Implemented** | `NotificationController`, `NotificationService`, `Views/Notification/{Index,Announcements}.cshtml`; Admin can publish Global and Course announcements and inspect course progress. |
| Final Course Grades & Transcripts (`Admin/FinalGrades`, `Admin/StudentTranscript`) | **Implemented** | `FinalGrade` entity (`AddFinalGrades`), `User.DateOfBirth` & `User.YearOfStudy` (`AddStudentTranscriptProfileFields`), `FinalGradeService`, cross-course ledger (`Views/Admin/FinalGrades.cshtml`), printable official student transcript (`Views/Admin/StudentTranscript.cshtml`), publication controls, and CSV export (`/Admin/ExportFinalGradesCsv`). |

---

## 3. Teacher Features

| Feature | Status | Evidence & Notes |
|---|---|---|
| Shared Faculty Dashboard (`Teacher/Dashboard`) | **Implemented** | `TeacherController.Dashboard` & `TeacherService` work; `ManageUrl` routes cleanly via `/Teacher/Courses/Details/{id}` and `/Teacher/CourseDetails/{id}`; `PendingReviewsCount` accurately counts latest `Submitted`/`Late` submissions. |
| My Courses & Course Details / Roster (`Teacher/Courses`, `CourseDetails`) | **Implemented** | `TeacherController.Courses`, `CourseDetails` scoped by `TeacherId` and TA assignments, with video progress drilldown (`StudentVideoProgress`). |
| Curriculum & Assessment Authoring Access | **Implemented** | `Teacher/CourseDetails.cshtml` has a "Manage Curriculum" button to `/Academic/Curriculum/{id}`, and `Curriculum.cshtml` "Back to Courses" routes Teachers to `/Teacher/Courses` and Admins to `/Academic/Course`. |
| Assignments, Quizzes & Books Overview | **Implemented** | `TeacherController.{Assignments,Quizzes,Books}` linked directly in `_Layout.cshtml` Teacher sidebar. |
| Review & Grade Assignment Submissions (`Teacher/Submissions`) | **Implemented** | `TeacherService.GradeSubmissionAsync` enforces ownership, `IsLatest == true`, `0..MaxScore`, feedback, and `IsDeleted` checks on `DownloadSubmission` & `DownloadAttachment`. |
| Configure Quiz `MaxAttempts` & Grade Essay Quizzes | **Implemented** | `MaxAttempts` editable in `AcademicController.EditQuiz` (future-only `MaxAttemptsAllowed`); `TeacherController.QuizSubmissions` & `GradeQuizSubmission` support manual Essay scoring and per-question feedback (`EssayQuizTests`). |
| Teacher Gradebook (`Teacher/Grades`) | **Implemented** | `TeacherService.GetTeacherGradesPagedAsync` filters graded assignments by `IsLatest`, displays best quiz scores, and supports server-side pagination. |
| Final Course Grades Management (`Teacher/FinalGrades`) | **Implemented** | `TeacherController.FinalGrades`, `SaveFinalGrade`, `CalculateFinalGrades`, `PublishFinalGrades` (`Views/Teacher/FinalGrades.cshtml`); unweighted draft calculation, `CanGrade` enforcement, and `GradeReleased` notifications. |
| Phase 5 Video Progress Monitoring, Discussions & Course Announcements | **Implemented** | `Teacher/CourseDetails` displays student video completion progress & `StudentVideoProgress` drilldown, direct "Discussions" links, and "Post Announcement" modal for owned courses. |

---

## 4. Teaching Assistant (`Assistance`) Features

| Feature | Status | Evidence & Notes |
|---|---|---|
| Shared Faculty Dashboard & Assigned Course Scoping | **Implemented** | `TeacherService` filters strictly to `CourseAssistants` (`CanGrade` defaults `false`; `CS301` seeded `CanGrade=true` only in Dev/Test). |
| View Assigned Course Roster, Books, Quizzes, Assignments | **Implemented** | `TeacherController` + `EnrollmentController.CourseStudents` enforce `CourseAssistants` membership; unassigned courses return 403/`null`. |
| Grade Submissions (`CanGrade == true` only) | **Implemented** | `TeacherService.GradeSubmissionAsync` and `GradeQuizSubmissionAsync` reject `CanGrade == false`; UI shows "View Only" badge when unpermitted. |
| Faculty Sidebar / Breadcrumb Navigation | **Implemented** | `_Layout.cshtml` uses `@dashboardArea` so TAs route to `/Teacher/Dashboard`, `/Teacher/Courses`, `/Teacher/Assignments`, `/Teacher/Quizzes`, `/Teacher/Books`, `/Teacher/Grades`, and `/Profile`. |
| Phase 5 Video Progress Monitoring & Discussion Moderation/Replies | **Implemented** | TAs view assigned course video progress and reply/pin/mark-answered/moderate lesson discussions (`DiscussionController`, `LessonDiscussionsIntegrationTestRunner`). |

---

## 5. Student Features

| Feature | Status | Evidence & Notes |
|---|---|---|
| Student Dashboard (`Student/Dashboard`) | **Implemented** | Displays enrolled courses, real `CurrentTermName` from active `Semester`, and course video completion progress (`StudentController.Dashboard`). |
| My Enrolled Courses & Course Overview | **Implemented** | `StudentController.Courses`, `MyCourses`, `CourseOverview` enforce enrollment and access rules. |
| Lesson Player & Device Video Streaming | **Implemented** | `StudentController.Lesson` + `StreamLessonVideo` (`/Student/Video/{fileName}`) serve authorized HTML5 `.mp4`/`.webm`/`.ogg` range streams with XSS-sanitized HTML (`HtmlSanitizationService`) and `< 90%` completion warning popup. |
| Book Reader (`Student/Book` & `StreamBookFile`) | **Implemented** | Serves authorized PDF-only resources (`/Student/BookFile/{fileName}.pdf`) via `BookStorageService` without inflating lesson completion percentages. |
| Quiz Taking, Draft Auto-Save & Result Breakdown | **Implemented** | Enforces `IsPublished`, snapshot `MaxAttemptsAllowed`, best score, exhaustion-gated answer reveal, DB-persisted UTC `QuizAttempts` timer (`DeadlineUtc` + 30s grace), pre-deadline draft auto-save, hardened PRG submission, and `QuestionType.Essay` support. |
| Assignment Submission & Resubmission | **Implemented** | Up to 5 files (<=10 MB, PDF/ZIP/DOCX magic-byte validated, stored outside `wwwroot` with rollback on batch error), HTTP/HTTPS URL, text response, `Late` flagging without penalty, full attempt history preserved. |
| Student Gradebook (`Student/Grades`) | **Implemented** | Displays assignments and best quiz scores with 50% Pass/Fail status and course filter. |
| Phase 5 Video Watch Tracking (`>=90%` + Resume) | **Implemented** | `VideoLessonProgress` tracks interval-merged qualifying watched playback, `LastPositionSeconds` resume, and gates `CompleteLesson` at `>= 90%` (`TASK-P2-02`). |
| Phase 5 Sequential Access & Multi-Prerequisites | **Implemented** | `CourseAccessMode` (`Free` vs `Sequential`) and `CourseItemPrerequisite` enforced server-side across `Learn`, `Lesson`, `Book`, `Quiz`, `Assignment`, `SubmitQuiz`, and `SubmitAssignment` (`TASK-P2-03`). |
| Phase 5 Discussions, In-App Notifications & Announcements | **Implemented** | Open Peer Discussion Q&A under lessons (`DiscussionController`), real-time navbar bell & `/Notifications`, and `/Announcements` feed (`TASK-P2-05`, `TASK-P2-06`). |
| Final Course Grades & Official Transcript (`Student/Transcript`, `ExportTranscriptPdf`) | **Implemented** | `StudentController.Transcript` & `ExportTranscriptPdf` (`Views/Student/Transcript.cshtml` + `_OfficialTranscript.cshtml` + `PdfReportService`) display and download standard A4 PDF official transcripts for released (`IsPublished == true`) final course scores, percentages, 50% Pass/Fail standing, AUB logo, Honor Medal badge & seal, student profile info (Name, ID, DOB, Year of Study, Major), and ornate borders (no letter grades or GPA). |
