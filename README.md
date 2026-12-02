# 🏛️ AUB Digital Academy — Monolithic ASP.NET Core MVC

An enterprise digital university portal and Learning Management System (LMS) built for the **ACLEDA University of Business (AUB)** using a unified **ASP.NET Core (.NET 10.0)** monolithic MVC architecture with **Microsoft SQL Server 2022** and **Docker Compose**.

---

## 📑 Project & Developer Documentation

* 📊 **[Work Progress & Audit Summary](./WORK_PROGRESS.md)** — Verified build, test, migration, and task completion status across Phases 1–6.
* 🧩 **[Feature Status Matrix](./docs/FEATURE_STATUS.md)** — Role-by-role breakdown of implemented features across Public/Auth, Admin, Teacher, TA, and Student portals.
* 🗺️ **[Development Roadmap](./docs/DEVELOPMENT_ROADMAP.md)** — Prioritized task history (`P0`–`P4`) and remaining future scale considerations.
* 📚 **[Documentation Hub](./docs/README.md)** — Index of all developer guides and specifications:
  * 🛣️ **[Routing & URL Conventions](./docs/ROUTING_CONVENTIONS.md)** — Role prefixes, PascalCase URLs, query vs route parameters, and AJAX response patterns.
  * 💎 **[Clean Code Principles & C# Standards](./docs/CODING_PRINCIPLES.md)** — Layered architecture, `[ActivatorUtilitiesConstructor]` rule, async/await guidelines, EF Core optimizations.
  * 🏛️ **[MVC Architecture & Razor Guide](./docs/MVC_ARCHITECTURE_GUIDE.md)** — Layout hierarchy (`_Layout`, `_WelcomeLayout`, `_AuthLayout`), ViewModels, Tag Helpers, `wwwroot` assets.
  * 🤖 **[Telegram 2FA & Bot Architecture](./docs/TELEGRAM_2FA_WORKFLOW.md)** — Bot commands (`/start`, `/link`), code life-cycle, private vs. supergroup rules, and log redaction.

---

## 🚀 Quick Start

### 1. Prerequisites
* **[Docker Desktop](https://www.docker.com/products/docker-desktop/)** (recommended for full environment with SQL Server 2022).
* **[.NET 10.0 SDK](https://dotnet.microsoft.com/download)** (for local development, EF Core migrations, and running the `xUnit` test suite).
* **Windows 11 Notice**: If you are using Windows 11 with **Smart App Control (SAC)** enabled, set Smart App Control to **Off** or **Evaluation** mode in *Windows Security > App & browser control* to prevent locally compiled binaries from being blocked (`0x800711C7`).

---

### 2. Run with Docker Compose (Recommended)

Copy `.env.example` to `.env`, configure `MSSQL_SA_PASSWORD`, `TELEGRAM_BOT_TOKEN`, and `JWT_SECRET` (at least 32 characters for API endpoints), and start the stack:
```powershell
docker compose up -d
```

To rebuild after source code edits:
```powershell
docker compose up --build -d
```

Once running, access the application:
* 🌐 **Public Website & Landing Page**: [http://localhost:5236](http://localhost:5236)
* 🔐 **Authentication Portal**: [http://localhost:5236/Account/Login](http://localhost:5236/Account/Login)
* 📊 **Executive Command Center (Admin)**: [http://localhost:5236/Admin](http://localhost:5236/Admin)
* 👨‍🏫 **Faculty Workspace (Teacher & Teaching Assistant)**: [http://localhost:5236/Teacher/Dashboard](http://localhost:5236/Teacher/Dashboard)
* 🎓 **Student Workspace**: [http://localhost:5236/Student/Dashboard](http://localhost:5236/Student/Dashboard)
* 👤 **Profile & Security Settings**: [http://localhost:5236/Profile](http://localhost:5236/Profile)

To stop services:
```powershell
docker compose down
```

---

### 3. Local Development Mode (Host)

If running SQL Server in Docker and compiling the .NET web application locally:
```powershell
# 1. Start SQL Server container
docker compose up -d sqlserver

# 2. Apply EF Core migrations (if needed)
dotnet ef database update

# 3. Run web application locally
dotnet run --urls "http://localhost:5236"
```

---

## ✨ Key Implemented Capabilities

* **Authentication, 2FA & Security:**
  * Four-role RBAC (`Admin`, `Teacher`, `Assistance`, `Student`) with University ID / Email login, lockout enforcement, and mandatory Telegram 2FA on Web Login, API JWT Login (`/api/Auth/login` -> `/api/Auth/verify-2fa`), and Google OAuth SSO.
  * Purpose-isolated Telegram OTP password recovery (`/Account/ForgotPassword` -> `/Account/ResetPassword`) and self-service Google account linking/unlinking with Telegram step-up OTP (`/Profile`).
  * `Ganss.Xss.HtmlSanitizer` allowlist sanitization against Stored XSS, `SecurityStamp` rotation/validation for both cookies and Bearer JWTs, rate limiting (`PasswordResetPolicy`, `TelegramStepUpPolicy`), and `LoginHistory` security audit logging (`/Admin/LoginHistory`).
* **Academic Structure, Curriculum & Media Storage:**
  * Full CRUD for Categories, Majors, Semesters, Courses, Chapters, Lessons, PDF Books, Quizzes, and Assignments.
  * Device-only lesson video uploads (`.mp4`, `.webm`, `.ogg`, up to 500 MB) and PDF-only book uploads (`.pdf`, up to 50 MB) stored outside `wwwroot` under `App_Data/Uploads/` with magic-byte validation and authorized streaming (`/Student/Video/{fileName}`, `/Student/BookFile/{fileName}.pdf`).
* **Learning, Video Tracking & Assessments (Phases 4 & 5):**
  * Anti-seek `>=90%` video watch tracking (`VideoLessonProgress`) with interval merging and resume position persistence.
  * Configurable Course Access Modes (`Free` vs `Sequential`) with multi-prerequisite enforcement (`CourseItemPrerequisite`), plus Student & Faculty video progress dashboards.
  * Quiz engine with `IsPublished` gating, future-only `MaxAttempts`, `QuizAttempts` DB-persisted UTC timers (`DeadlineUtc` + 30s grace), pre-deadline draft auto-save, `QuestionType.Essay` authoring & manual faculty grading, and exhaustion-gated answer reveal.
  * Assignment submissions & resubmissions (up to 5 files <= 10 MB, PDF/ZIP/DOCX magic-byte validation, HTTP/HTTPS URLs, text) with `IsLatest` grading and Admin soft-delete/restore (`/Admin/Files`).
  * Lesson discussions with faculty moderation (`DiscussionController`) and in-app Notification Center & Global/Course Announcements (`NotificationController`).
* **Admin Operations, Standard PDF Reports & Final Grades:**
  * Live DB-backed Admin modules: Academic Schedule (`/Admin/Schedule`), Fee Payments (`/Admin/Payments`), Billing Invoices (`/Admin/Invoices`), Teacher & TA Payroll (`/Admin/Payroll`), Reports & Analytics with CSV/PDF export (`/Admin/Reports`, `/Admin/ExportReportsPdf`), System Settings & Lookups (`/Admin/Settings`), Login Audit History (`/Admin/LoginHistory`), and Final Course Grades (`/Admin/FinalGrades`, `/Admin/StudentTranscript/{studentId}`, `/Admin/ExportFinalGradesCsv`, `/Admin/ExportStudentTranscriptPdf/{studentId}`).
  * Server-side A4 PDF document generation via `QuestPDF` (`IPdfReportService` / `PdfReportService`, replacing browser `window.print()`) for Executive Dashboard (`/Admin/ExportDashboardPdf`), Reports & Analytics (`/Admin/ExportReportsPdf`), and Official Academic Transcripts (`/Student/ExportTranscriptPdf`, `/Admin/ExportStudentTranscriptPdf/{studentId}`) featuring AUB logo, Honor Medal emblem & seal, student profile metadata (Name, ID, DOB, Year of Study, Major), ornate print borders, and 50% Pass/Fail standing (no letter grades or GPA).
  * Batched N+1-free enrollment activity lookups and server-side pagination (`_PaginationPartial.cshtml`) across major management tables.

---

## 👥 Four-Role System & Seeded Baseline Accounts

The platform strictly enforces **four distinct business roles** with end-to-end server-side authorization:

| Role | University ID | Email / Login ID | Password | Scope & Responsibilities | Verification Status |
|---|---|---|---|---|---|
| **Admin** | `ADMIN001` | `admin@aub.com` | `admin123` | System management, user CRUD & roles, academic lookups, operations/finance, login audit, and full course management. | Active & Verified *(Dev/Test seed when empty)* |
| **Teacher** | `TCH001` | `teacher@aub.com` | `teacher123` | Primary faculty instructor; owns assigned courses, authors curriculum/assessments, monitors progress, moderates discussions, posts course announcements, and grades submissions/essays. | Active & Verified *(Dev/Test seed when empty)* |
| **Assistance** | `TA001` | `ta@aub.com` | `assistance123` | Teaching Assistant; access scoped strictly to assigned courses via `CourseAssistant`. Grades submissions only when `CanGrade == true`. | Active & Verified *(Assigned to CS301 in Dev/Test)* |
| **Student** | `STU001` | `student@aub.com` | `student123` | Enrolled learner; watches lessons, reads PDF books, takes quizzes, submits assignments, participates in discussions, and tracks grades/progress. | Active & Verified *(Dev/Test seed when empty)* |

*Note: `SeedData.InitializeAsync` creates baseline accounts only when the user store is empty in `Development` or `Testing` environments and never overwrites existing passwords, active flags, or roles. Self-service student registration is available at `/Account/Register`.*

---

## 🛡️ Teaching Assistant (Assistance) Architecture

The system implements the **Teaching Assistant** role following strict Principle of Least Privilege:

1. **Course Scoping**: TAs can only view course learning materials and student rosters for courses where they are explicitly assigned in the `CourseAssistants` join table. Unassigned courses return `403 Forbidden` / `null`.
2. **Conditional Grading (`CanGrade`)**:
   * TA grading authority is controlled per course assignment via `CourseAssistant.CanGrade` (defaults to `false`).
   * When `CanGrade == false`, grading action buttons in the UI are locked to "View Only" and all backend grading endpoints reject submission edits.
   * On seeded course `CS301` in `Development`/`Testing`, `ta@aub.com` has `CanGrade = true` to verify active evaluation workflows.
3. **Shared Faculty Dashboard**:
   * Both `Teacher` and `Assistance` share the unified Faculty Dashboard at `/Teacher/Dashboard`.
   * The dashboard dynamically displays role badges (`Instructor` vs. `Teaching Assistant`) and filters course cards strictly to the authenticated user's assigned scope.
4. **Administrative Assignment**:
   * Only Administrators assign or unassign Teaching Assistants to courses.

---

## 🤖 Telegram 2FA Bot Setup

The application features mandatory Two-Factor Authentication integrated with the official Telegram bot **[@AUBLinkBot](https://t.me/AUBLinkBot)**:

1. Open Telegram on your phone or desktop and search for **`@AUBLinkBot`**.
2. Start the bot by sending **`/start`** (or follow the `/start link_<token>` deep link shown on `/Account/LinkTelegram`).
3. Link your account to Telegram by sending:
   ```text
   /link <YourStudentID>
   ```
   *(Example: `/link STU001` or `/link TA001`)*.
4. When you sign in on the web portal, API, Google OAuth, or perform step-up security actions, single-use 6-digit verification codes are dispatched directly into your private Telegram chat.
5. Bot tokens, OTPs, and link secrets are sanitized from logs via `TelegramLogSanitizer` and `TelegramHttpClientLogger`.

---

## 📂 Project Structure Map

```text
AUB-Digital-Academy/
├── AUBDigitalAcademy.slnx            # Solution file (App + xUnit Test Project)
├── AUBDigitalAcademy.csproj          # .NET 10.0 Web Application Project
├── docker-compose.yml                # Multi-container orchestration (App + SQL Server 2022)
├── Dockerfile                        # Multi-stage production container build
├── .env                              # Local environment variables & credentials (git-ignored)
├── .env.example                      # Environment variables template
├── Program.cs                        # App bootstrap, auth policies, rate limiters, DI, middleware
├── appsettings.json                  # Configuration, connection strings & bot settings
├── README.md                         # Project overview & quick start
├── WORK_PROGRESS.md                  # Verified build, test, and milestone tracking
│
├── 📁 docs/                          # Official Developer Documentation & Audits
│   ├── README.md                     # Documentation Hub index
│   ├── CODING_PRINCIPLES.md          # C# standards & clean code rules
│   ├── ROUTING_CONVENTIONS.md        # Route taxonomies, casing & parameters
│   ├── MVC_ARCHITECTURE_GUIDE.md     # ViewModels, Razor layouts & Tag Helpers
│   ├── TELEGRAM_2FA_WORKFLOW.md      # Bot commands, code lifecycle, linking & redaction
│   ├── FEATURE_STATUS.md             # Role-by-role feature status matrix
│   ├── DEVELOPMENT_ROADMAP.md        # Completed & remaining roadmap tasks
│   └── project.md                    # Product specification baseline
│
├── 📁 Controllers/                   # MVC & API Controllers
│   ├── AcademicController.cs         # Courses, lookups, curriculum authoring, TA assignments
│   ├── AccountController.cs          # Login, Register, Telegram 2FA, Google OAuth, Password Reset
│   ├── AdminController.cs            # Executive dashboard, files, login history, ops/finance modules
│   ├── Api/AuthController.cs         # API JWT + 2FA endpoints (/api/Auth/*, /api/admin/me)
│   ├── DashboardController.cs        # Role-aware dashboard redirector
│   ├── DiscussionController.cs       # Lesson discussion threads, replies & faculty moderation
│   ├── EnrollmentController.cs       # Enrollment management & course rosters
│   ├── HomeController.cs             # Public landing catalog & privacy/error pages
│   ├── NotificationController.cs     # Notification center APIs & Global/Course announcements
│   ├── SettingsController.cs         # User /Profile & Google account linking/unlinking step-up
│   ├── StudentController.cs          # Learning portal, video/book streaming, quizzes, assignments
│   ├── TeacherController.cs          # Faculty dashboard, courses, grading (assignments + essays)
│   └── UserController.cs             # Admin user management CRUD, roles & status toggles
│
├── 📁 Data/                          # EF Core DbContext, 15 Migrations & SeedData
│   ├── 📁 Migrations/                # SQL Server EF Core schema migrations
│   ├── 📄 ApplicationDbContext.cs    # Relational schema, indexes & delete behaviors
│   └── 📄 SeedData.cs                # Dev/Test baseline seeder (4 roles & sample courses)
│
├── 📁 Models/                        # Domain Entities, Enums & ViewModels
│   ├── 📁 Enums/                     # CourseAccessMode, ItemType, QuestionType, QuizAttemptStatus, etc.
│   └── 📁 ViewModels/                # Strongly-typed Razor ViewModels & PagedResult/Pagination
│
├── 📁 Services/                      # Decomposed Business Logic & Storage Services
│   ├── 📁 Interfaces/                # 25+ service contracts & operation result records
│   └── 📁 Implementations/           # Focused services (Auth, Course, CurriculumAuthoring, Quiz,
│                                     # Assignment, StudentLearning, Gradebook, FinalGrade, Curriculum facade,
│                                     # AcademicLookup, Admin, AdminOperations, Teacher, User,
│                                     # Enrollment, Discussion, Notification, GoogleAuth, Telegram,
│                                     # HtmlSanitization, Assignment/Video/BookStorage)
│
├── 📁 Views/                         # Server-rendered Razor views (.cshtml)
│   ├── 📁 Academic/                  # Course, Category, Major, Semester, Curriculum, QuizQuestions
│   ├── 📁 Account/                   # Login, Register, LinkTelegram, VerifyTelegram, ResetPassword
│   ├── 📁 Admin/                     # Index, Files, FinalGrades, StudentTranscript, LoginHistory,
│   │                                 # Reports, Settings, Schedule, Payments, Invoices, Payroll
│   ├── 📁 Enrollment/                # Index, CourseStudents
│   ├── 📁 Home/                      # Public catalog landing & Privacy
│   ├── 📁 Notification/              # Notification Center & Announcements
│   ├── 📁 Settings/                  # Profile & Google Security management
│   ├── 📁 Shared/                    # _Layout, _Sidebar, _WelcomeLayout, _AuthLayout,
│   │                                 # _PaginationPartial, _OfficialTranscript
│   ├── 📁 Student/                   # Dashboard, MyCourses, CourseOverview, Lesson, Book, Quiz,
│   │                                 # QuizResult, Assignment, Grades, Transcript
│   ├── 📁 Teacher/                   # Dashboard, Courses, CourseDetails, Assignments, Submissions,
│   │                                 # Quizzes, QuizSubmissions, Books, Grades, FinalGrades
│   └── 📁 User/                      # Index, Create, Edit, Details, ResetPassword
│
├── 📁 tests/
│   └── 📁 AUBDigitalAcademy.Tests/   # Dedicated xUnit test project (67 tests)
│       ├── 📁 Infrastructure/        # TestWebApplicationFactory, TestDatabaseGuard, TestAuthHandler
│       ├── 📁 LegacyRunners/         # 33 migrated integration test suites
│       ├── 📁 Security/              # HttpEndpointSecurityTests (WebApplicationFactory HTTP/auth/CSRF)
│       ├── 📄 AdminOperationsTests.cs
│       ├── 📄 EssayQuizTests.cs
│       ├── 📄 FinalGradesTests.cs
│       ├── 📄 LegacyRunnerTests.cs
│       ├── 📄 LoginHistoryTests.cs
│       ├── 📄 PdfReportsTests.cs
│       └── 📄 PerformanceAndDecompositionTests.cs
│
└── 📁 wwwroot/                       # Client CSS, JS, images, logos, and vendored libraries
```

---

## 🧪 Automated Testing

The solution includes a dedicated xUnit test project ([`tests/AUBDigitalAcademy.Tests/`](./tests/AUBDigitalAcademy.Tests)) using `WebApplicationFactory<Program>` against the isolated `AUBDigitalAcademy_Test` database (guarded by `TestDatabaseGuard` and `TestDatabaseInitializer`):

```powershell
# Build solution (App + Tests)
dotnet build AUBDigitalAcademy.slnx

# Run full xUnit test suite (67 tests: HTTP security, Admin ops, Essay quiz, Final grades, PDF reports, Login audit, Performance, and 33 legacy runners)
dotnet test AUBDigitalAcademy.slnx --no-build
```

Live Telegram bot connectivity checks remain available via CLI flags on the main app:
```powershell
dotnet run -- --test-telegram-bot
dotnet run -- --test-telegram-polling
```

---

## 🔐 Key Architecture & Security Specifications

* **Technology Stack**: .NET 10, C# 13, ASP.NET Core MVC, EF Core 10.0.5, Microsoft SQL Server 2022, Bootstrap 5.3.3, `HtmlSanitizer` `11.0.26`.
* **Four Business Roles**: Strictly defined and managed as `Admin`, `Teacher`, `Assistance`, and `Student`.
* **Centralized Authorization**: Declarative policies (`RequireAdmin`, `RequireTeacher`, `RequireAssistance`, `RequireStudent`, `RequireFaculty`, `RequireCourseStaff`) registered in `Program.cs`.
* **Granular Scoping**: `CourseAssistant` join entity with unique index on `(CourseId, AssistantId)` prevents cross-course leakage and duplicate assignments; `CanGrade` enforces server-side grading checks.
* **Cookie & JWT Protection**: Secure `HttpOnly`, `SameSite=Lax`, sliding 8-hour sessions with persisted Data Protection keys; strict HS256 JWT validation with `SecurityStamp` validation across all protected `/api/*` endpoints.
* **CSRF & XSS Immunity**: `[ValidateAntiForgeryToken]` across mutating MVC actions and `IHtmlSanitizationService` allowlist sanitization on stored HTML and resource URLs.
* **Mandatory 2FA & Audit**: Telegram single-use 6-digit codes with 10-minute expiry, 5-attempt limits, purpose isolation (`RST:`, `GLK:`, `GUL:`), rate limiting, and `LoginHistory` audit trails.
