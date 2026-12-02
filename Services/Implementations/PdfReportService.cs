using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AUBDigitalAcademy.Services.Implementations;

public class PdfReportService : IPdfReportService
{
    private const string Navy = "#002B5C";
    private const string NavyLight = "#004080";
    private const string Gold = "#C59B27";
    private const string GoldBg = "#FFFBEB";
    private const string GoldText = "#7C5C0C";
    private const string SlateText = "#0F172A";
    private const string MutedText = "#64748B";
    private const string BorderGray = "#CBD5E1";
    private const string SoftBg = "#F8FAFC";
    private const string PassGreen = "#166534";
    private const string PassBg = "#DCFCE7";
    private const string FailRed = "#991B1B";
    private const string FailBg = "#FEE2E2";

    private const string HonorMedalSvg = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64">
          <circle cx="32" cy="26" r="21" fill="#FDE68A" stroke="#002B5C" stroke-width="3"/>
          <circle cx="32" cy="26" r="16" fill="#D4A72C" stroke="#9A7414" stroke-width="1.5"/>
          <polygon points="32,14 35.6,21.4 43.8,22.6 37.9,28.3 39.3,36.5 32,32.6 24.7,36.5 26.1,28.3 20.2,22.6 28.4,21.4" fill="#002B5C"/>
          <polygon points="22,43 16,60 26,54 32,62 32,45" fill="#002B5C"/>
          <polygon points="42,43 48,60 38,54 32,62 32,45" fill="#004080"/>
        </svg>
        """;

    private const string SealStampSvg = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 80 80">
          <circle cx="40" cy="40" r="36" fill="#FFFBEB" stroke="#C59B27" stroke-width="3"/>
          <circle cx="40" cy="40" r="30" fill="none" stroke="#002B5C" stroke-width="1.5" stroke-dasharray="3,2"/>
          <polygon points="40,16 44,25 54,26 47,33 49,43 40,38 31,43 33,33 26,26 36,25" fill="#C59B27" stroke="#002B5C" stroke-width="1"/>
          <text x="40" y="58" text-anchor="middle" font-family="Arial, sans-serif" font-size="8" font-weight="bold" fill="#002B5C">AUB SEAL</text>
        </svg>
        """;

    private readonly byte[]? _logoBytes;

    static PdfReportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public PdfReportService(IWebHostEnvironment? environment = null)
    {
        _logoBytes = ResolveLogoBytes(environment);
    }

    private static byte[]? ResolveLogoBytes(IWebHostEnvironment? environment)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(environment?.WebRootPath))
        {
            candidates.Add(Path.Combine(environment.WebRootPath, "logos", "logo.png"));
        }

        candidates.Add(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "logos", "logo.png"));

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                return File.ReadAllBytes(path);
            }
        }

        return null;
    }

    // =========================================================================
    // 1. OFFICIAL ACADEMIC TRANSCRIPT PDF (A4 PORTRAIT, ORNATE BORDER & SEAL)
    // =========================================================================

    public byte[] GenerateTranscriptPdf(StudentTranscriptViewModel model)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(20, Unit.Point);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(9).FontColor(SlateText));

                page.Content()
                    .Border(3).BorderColor(Navy)
                    .Padding(4)
                    .Border(1.5f).BorderColor(Gold)
                    .Padding(16)
                    .Column(col =>
                    {
                        col.Spacing(10);

                        // Letterhead: Logo + Institution + Honor Medal Box
                        col.Item().BorderBottom(2).BorderColor(Navy).PaddingBottom(10).Row(row =>
                        {
                            if (_logoBytes != null)
                            {
                                row.AutoItem().PaddingRight(10).Height(48).Image(_logoBytes).FitHeight();
                            }

                            row.RelativeItem().Column(left =>
                            {
                                left.Item().Text("ACLEDA UNIVERSITY OF BUSINESS")
                                    .FontSize(14).Bold().FontColor(Navy);
                                left.Item().Text("AUB DIGITAL ACADEMY • OFFICE OF THE REGISTRAR")
                                    .FontSize(8).Bold().FontColor("#9A7414").LetterSpacing(0.06f);
                                left.Item().PaddingTop(2).Text(t =>
                                {
                                    t.Span("Ref: ").FontSize(7.5f).FontColor(MutedText);
                                    t.Span(model.TranscriptReferenceCode).FontSize(7.5f).Bold().FontColor(SlateText);
                                    t.Span("   |   Issued: ").FontSize(7.5f).FontColor(MutedText);
                                    t.Span(model.GeneratedAtUtc.ToString("MMM dd, yyyy")).FontSize(7.5f).Bold().FontColor(SlateText);
                                });
                            });

                            row.AutoItem()
                                .Background(GoldBg)
                                .Border(1.2f).BorderColor(Gold)
                                .PaddingHorizontal(10).PaddingVertical(6)
                                .Row(medal =>
                                {
                                    medal.AutoItem().Width(32).Height(32).Svg(HonorMedalSvg);
                                    medal.AutoItem().PaddingLeft(8).Column(m =>
                                    {
                                        m.Item().Text("ACADEMIC DISTINCTION").FontSize(6.5f).Bold().FontColor(GoldText);
                                        m.Item().Text(model.HonorTitle).FontSize(8.5f).Bold().FontColor(Navy);
                                    });
                                });
                        });

                        // Official Title Banner
                        col.Item()
                            .Background(Navy)
                            .BorderBottom(3).BorderColor(Gold)
                            .PaddingVertical(6).PaddingHorizontal(10)
                            .AlignCenter()
                            .Text("OFFICIAL ACADEMIC TRANSCRIPT")
                            .FontSize(11).Bold().FontColor(Colors.White).LetterSpacing(0.14f);

                        // Student Profile Information Box
                        col.Item()
                            .Background(SoftBg)
                            .Border(1).BorderColor(BorderGray)
                            .BorderLeft(4).BorderColor(Navy)
                            .Padding(10)
                            .Table(grid =>
                            {
                                grid.ColumnsDefinition(c =>
                                {
                                    c.RelativeColumn();
                                    c.RelativeColumn();
                                    c.RelativeColumn();
                                    c.RelativeColumn();
                                });

                                AddInfoCell(grid, "Student Full Name", model.StudentName);
                                AddInfoCell(grid, "Student / University ID", string.IsNullOrWhiteSpace(model.UniversityId) ? "Not Assigned" : model.UniversityId);
                                AddInfoCell(grid, "Date of Birth (DOB)", model.DateOfBirth.HasValue ? model.DateOfBirth.Value.ToString("MMMM dd, yyyy") : "Not Specified");
                                AddInfoCell(grid, "Year of Study", model.YearOfStudy.HasValue ? $"Year {model.YearOfStudy.Value}" : "Not Specified");

                                AddInfoCell(grid, "Major / Program", string.IsNullOrWhiteSpace(model.PrimaryMajor) ? "General Studies" : model.PrimaryMajor);
                                AddInfoCell(grid, "Institutional Email", string.IsNullOrWhiteSpace(model.StudentEmail) ? "N/A" : model.StudentEmail);
                                AddInfoCell(grid, "Completed / Enrolled", $"{model.ReleasedGradesCount} / {model.EnrolledCoursesCount}");
                                AddInfoCell(grid, "Issue Timestamp (UTC)", model.GeneratedAtUtc.ToString("MMM dd, yyyy HH:mm"));
                            });

                        // Summary KPI Boxes
                        col.Item().Row(kpi =>
                        {
                            kpi.Spacing(8);
                            AddTranscriptKpi(kpi.RelativeItem(), model.ReleasedGradesCount.ToString(), "Released Courses", Navy);
                            AddTranscriptKpi(kpi.RelativeItem(), model.PassedCoursesCount.ToString(), "Passed Courses", PassGreen);
                            AddTranscriptKpi(kpi.RelativeItem(), $"{model.OverallAveragePercentage}%", "Overall Average", Navy);
                            AddTranscriptKpi(kpi.RelativeItem(), "50%", "Pass Threshold", GoldText);
                        });

                        // Course Results Table
                        if (model.Records.Any())
                        {
                            col.Item().Table(table =>
                            {
                                table.ColumnsDefinition(c =>
                                {
                                    c.ConstantColumn(58);  // Code
                                    c.RelativeColumn(2.4f); // Title & Major
                                    c.RelativeColumn(1.1f); // Semester
                                    c.RelativeColumn(1.2f); // Instructor
                                    c.ConstantColumn(62);  // Raw Score
                                    c.ConstantColumn(48);  // Percent
                                    c.ConstantColumn(56);  // Standing
                                });

                                table.Header(header =>
                                {
                                    foreach (var h in new[] { "Code", "Course Title", "Semester", "Instructor", "Score", "Percent", "Standing" })
                                    {
                                        header.Cell()
                                            .Background(Navy)
                                            .Border(0.5f).BorderColor(Navy)
                                            .PaddingVertical(5).PaddingHorizontal(6)
                                            .Text(h.ToUpperInvariant())
                                            .FontSize(7.5f).Bold().FontColor(Colors.White);
                                    }
                                });

                                for (int i = 0; i < model.Records.Count; i++)
                                {
                                    var r = model.Records[i];
                                    var rowBg = i % 2 == 1 ? SoftBg : "#FFFFFF";

                                    table.Cell().Background(rowBg).Border(0.5f).BorderColor(BorderGray).Padding(5)
                                        .Text(r.CourseCode).Bold().FontSize(8.5f);

                                    table.Cell().Background(rowBg).Border(0.5f).BorderColor(BorderGray).Padding(5).Column(tc =>
                                    {
                                        tc.Item().Text(r.CourseTitle).SemiBold().FontSize(8.5f);
                                        tc.Item().Text(r.MajorName).FontSize(7).FontColor(MutedText);
                                        if (!string.IsNullOrWhiteSpace(r.Remarks))
                                        {
                                            tc.Item().Text($"Note: {r.Remarks}").Italic().FontSize(7).FontColor(MutedText);
                                        }
                                    });

                                    table.Cell().Background(rowBg).Border(0.5f).BorderColor(BorderGray).Padding(5)
                                        .Text(r.SemesterName).FontSize(8);

                                    table.Cell().Background(rowBg).Border(0.5f).BorderColor(BorderGray).Padding(5)
                                        .Text(r.InstructorName).FontSize(8);

                                    table.Cell().Background(rowBg).Border(0.5f).BorderColor(BorderGray).Padding(5)
                                        .Text($"{r.Score} / {r.MaxScore}").SemiBold().FontSize(8);

                                    table.Cell().Background(rowBg).Border(0.5f).BorderColor(BorderGray).Padding(5)
                                        .Text($"{r.Percentage}%").Bold().FontSize(8.5f);

                                    table.Cell().Background(rowBg).Border(0.5f).BorderColor(BorderGray).Padding(5).AlignCenter()
                                        .Background(r.IsPassed ? PassBg : FailBg)
                                        .PaddingVertical(2).PaddingHorizontal(4)
                                        .Text(r.IsPassed ? "PASSED" : "FAILED")
                                        .FontSize(7).Bold().FontColor(r.IsPassed ? PassGreen : FailRed);
                                }

                                table.Footer(footer =>
                                {
                                    footer.Cell().ColumnSpan(4).Background("#EFF6FF").Border(0.5f).BorderColor("#93C5FD").Padding(6)
                                        .AlignRight()
                                        .Text($"Cumulative Unweighted Summary ({model.PassedCoursesCount} / {model.ReleasedGradesCount} Passed)")
                                        .Bold().FontSize(8).FontColor(Navy);

                                    footer.Cell().Background("#EFF6FF").Border(0.5f).BorderColor("#93C5FD").Padding(6)
                                        .Text("—").Bold().FontSize(8).FontColor(Navy);

                                    footer.Cell().Background("#EFF6FF").Border(0.5f).BorderColor("#93C5FD").Padding(6)
                                        .Text($"{model.OverallAveragePercentage}%").Bold().FontSize(8.5f).FontColor(Navy);

                                    footer.Cell().Background("#EFF6FF").Border(0.5f).BorderColor("#93C5FD").Padding(6)
                                        .AlignCenter()
                                        .Text(model.PassedCoursesCount == model.ReleasedGradesCount ? "PASSING" : "REVIEW")
                                        .Bold().FontSize(7.5f).FontColor(Navy);
                                });
                            });
                        }
                        else
                        {
                            col.Item()
                                .Background(SoftBg)
                                .Border(1).BorderColor(BorderGray)
                                .Padding(18)
                                .AlignCenter()
                                .Column(empty =>
                                {
                                    empty.Item().AlignCenter().Text("No Released Final Course Grades Yet").Bold().FontSize(10).FontColor(Navy);
                                    empty.Item().AlignCenter().Text("Official final grades will appear here once published by faculty or the Office of the Registrar.")
                                        .FontSize(8).FontColor(MutedText);
                                });
                        }

                        // Signatures & Gold Seal
                        col.Item().PaddingTop(8).BorderTop(1).BorderColor(BorderGray).PaddingTop(10).Row(sig =>
                        {
                            sig.RelativeItem().AlignBottom().Column(left =>
                            {
                                left.Item().PaddingTop(24).PaddingHorizontal(16).BorderTop(1).BorderColor(SlateText);
                                left.Item().PaddingTop(4).AlignCenter().Text("Dean of Academic Affairs").FontSize(8).Bold().FontColor(Navy);
                                left.Item().AlignCenter().Text("ACLEDA University of Business").FontSize(7).FontColor(MutedText);
                            });

                            sig.AutoItem().PaddingHorizontal(16).AlignCenter().Width(64).Height(64).Svg(SealStampSvg);

                            sig.RelativeItem().AlignBottom().Column(right =>
                            {
                                right.Item().PaddingTop(24).PaddingHorizontal(16).BorderTop(1).BorderColor(SlateText);
                                right.Item().PaddingTop(4).AlignCenter().Text("University Registrar").FontSize(8).Bold().FontColor(Navy);
                                right.Item().AlignCenter().Text($"Ref: {model.TranscriptReferenceCode}").FontSize(7).FontColor(MutedText);
                            });
                        });

                        // Policy Footer Note
                        col.Item().BorderTop(0.5f).BorderColor(BorderGray).PaddingTop(6).AlignCenter().Text(t =>
                        {
                            t.Span("Grading Standard: ").Bold().FontSize(7).FontColor(MutedText);
                            t.Span("Raw scores and percentages with a 50% minimum passing threshold (Pass / Fail). ").FontSize(7).FontColor(MutedText);
                            t.Span($"Digitally generated by AUB Digital Academy on {model.GeneratedAtUtc:MMMM dd, yyyy 'at' HH:mm 'UTC'}.").FontSize(7).FontColor(MutedText);
                        });
                    });
            });
        }).GeneratePdf();
    }

    // =========================================================================
    // 2. ADMIN EXECUTIVE DASHBOARD REPORT PDF (A4 PORTRAIT)
    // =========================================================================

    public byte[] GenerateDashboardReportPdf(AdminDashboardViewModel model)
    {
        var generatedUtc = DateTime.UtcNow;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(24, Unit.Point);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(9).FontColor(SlateText));

                page.Header().Element(h => ComposeReportHeader(
                    h,
                    "Executive Command Center — Institutional Dashboard Report",
                    $"Term: {model.CurrentSemesterName}  |  Prepared for: {model.AdminFullName}",
                    generatedUtc));

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(12);

                    // 5 Core KPIs
                    col.Item().Row(row =>
                    {
                        row.Spacing(6);
                        AddMetricCard(row.RelativeItem(), "Total Students", model.TotalStudents.ToString(), "Registered accounts", Navy);
                        AddMetricCard(row.RelativeItem(), "Active Courses", model.PublishedCourses.ToString(), $"of {model.TotalCourses} total", "#0369A1");
                        AddMetricCard(row.RelativeItem(), "Enrollments", model.TotalEnrollments.ToString(), "Course registrations", PassGreen);
                        AddMetricCard(row.RelativeItem(), "Faculty Staff", model.TotalTeachers.ToString(), "Active instructors", "#6D28D9");
                        AddMetricCard(row.RelativeItem(), "Quizzes", model.TotalQuizzes.ToString(), $"{model.TotalModules} modules", GoldText);
                    });

                    // Catalog Status Banner
                    col.Item()
                        .Background(model.DraftCourses > 0 ? GoldBg : "#F0FDF4")
                        .Border(1).BorderColor(model.DraftCourses > 0 ? Gold : "#86EFAC")
                        .Padding(8)
                        .Text(model.DraftCourses > 0
                            ? $"Attention: {model.DraftCourses} course(s) remain in Draft status and are not yet visible in the student catalog."
                            : $"All {model.TotalCourses} course(s) in the catalog are published and active for student enrollments.")
                        .FontSize(8.5f).SemiBold().FontColor(model.DraftCourses > 0 ? GoldText : PassGreen);

                    // Major & Semester Distribution
                    col.Item().Row(row =>
                    {
                        row.Spacing(10);

                        row.RelativeItem().Column(left =>
                        {
                            left.Item().PaddingBottom(4).Text("Students by Academic Major").FontSize(10).Bold().FontColor(Navy);
                            left.Item().Table(table =>
                            {
                                table.ColumnsDefinition(c =>
                                {
                                    c.RelativeColumn(2);
                                    c.ConstantColumn(45);
                                    c.ConstantColumn(52);
                                    c.ConstantColumn(45);
                                });

                                AddSimpleHeader(table, "Major", "Code", "Students", "Share");
                                if (model.MajorsDistribution.Any())
                                {
                                    foreach (var m in model.MajorsDistribution)
                                    {
                                        AddSimpleRow(table, m.MajorName, m.MajorCode, m.StudentCount.ToString(), $"{m.Percentage}%");
                                    }
                                }
                                else
                                {
                                    table.Cell().ColumnSpan(4).Padding(6).Text("No major distribution data.").FontColor(MutedText);
                                }
                            });
                        });

                        row.RelativeItem().Column(right =>
                        {
                            right.Item().PaddingBottom(4).Text("Semester Activity Summary").FontSize(10).Bold().FontColor(Navy);
                            right.Item().Table(table =>
                            {
                                table.ColumnsDefinition(c =>
                                {
                                    c.RelativeColumn(2);
                                    c.ConstantColumn(48);
                                    c.ConstantColumn(52);
                                    c.ConstantColumn(45);
                                });

                                AddSimpleHeader(table, "Semester", "Courses", "Enrolled", "Status");
                                if (model.SemesterDistribution.Any())
                                {
                                    foreach (var s in model.SemesterDistribution)
                                    {
                                        AddSimpleRow(table, s.SemesterName, s.CourseCount.ToString(), s.EnrollmentCount.ToString(), s.IsCurrent ? "Current" : "Term");
                                    }
                                }
                                else
                                {
                                    table.Cell().ColumnSpan(4).Padding(6).Text("No semester summary data.").FontColor(MutedText);
                                }
                            });
                        });
                    });

                    // Recent Enrollments
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("Recent Student Enrollments").FontSize(10).Bold().FontColor(Navy);
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.6f);
                                c.ConstantColumn(70);
                                c.RelativeColumn(1.8f);
                                c.ConstantColumn(55);
                                c.ConstantColumn(72);
                            });

                            AddSimpleHeader(table, "Student", "ID", "Course", "Progress", "Enrolled");
                            if (model.RecentEnrollments.Any())
                            {
                                foreach (var e in model.RecentEnrollments.Take(12))
                                {
                                    AddSimpleRow(
                                        table,
                                        e.StudentName,
                                        e.UniversityId,
                                        $"{e.CourseCode} — {e.CourseTitle}",
                                        $"{e.ProgressPercentage}%",
                                        e.EnrolledAt.ToString("MMM dd, yyyy"));
                                }
                            }
                            else
                            {
                                table.Cell().ColumnSpan(5).Padding(6).Text("No recent student enrollments.").FontColor(MutedText);
                            }
                        });
                    });

                    // Recent Quizzes
                    if (model.RecentQuizzes.Any())
                    {
                        col.Item().Column(sec =>
                        {
                            sec.Item().PaddingBottom(4).Text("Recent Quizzes & Assessments").FontSize(10).Bold().FontColor(Navy);
                            sec.Item().Table(table =>
                            {
                                table.ColumnsDefinition(c =>
                                {
                                    c.RelativeColumn(2);
                                    c.RelativeColumn(1.5f);
                                    c.ConstantColumn(55);
                                    c.ConstantColumn(55);
                                    c.ConstantColumn(60);
                                });

                                AddSimpleHeader(table, "Quiz Title", "Course", "Questions", "Time", "Status");
                                foreach (var q in model.RecentQuizzes.Take(10))
                                {
                                    AddSimpleRow(
                                        table,
                                        q.Title,
                                        q.CourseCode,
                                        q.QuestionCount.ToString(),
                                        q.TimeLimitMinutes > 0 ? $"{q.TimeLimitMinutes}m" : "Untimed",
                                        q.IsPublished ? "Published" : "Draft");
                                }
                            });
                        });
                    }
                });

                page.Footer().Element(f => ComposeReportFooter(f, "AUB Digital Academy — Executive Dashboard Report", generatedUtc));
            });
        }).GeneratePdf();
    }

    // =========================================================================
    // 3. ADMIN REPORTS & ANALYTICS PDF (A4 LANDSCAPE)
    // =========================================================================

    public byte[] GenerateAnalyticsReportPdf(
        AdminReportsViewModel model,
        string? semesterLabel = null,
        string? majorLabel = null)
    {
        var generatedUtc = DateTime.UtcNow;
        var filterSummary = $"Semester: {semesterLabel ?? "All Semesters"}  |  Major: {majorLabel ?? "All Majors"}";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(22, Unit.Point);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontColor(SlateText));

                page.Header().Element(h => ComposeReportHeader(
                    h,
                    "Academic Reports & Analytics Summary",
                    filterSummary,
                    generatedUtc));

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(10);

                    // 6 KPI Summary Cards
                    col.Item().Row(row =>
                    {
                        row.Spacing(6);
                        AddMetricCard(row.RelativeItem(), "Courses", model.TotalCourses.ToString(), "Filtered catalog", Navy);
                        AddMetricCard(row.RelativeItem(), "Enrollments", model.TotalEnrollments.ToString(), "Student seats", "#0369A1");
                        AddMetricCard(row.RelativeItem(), "Quiz Pass Rate", $"{model.OverallQuizPassRate}%", $"{model.TotalQuizSubmissions} submissions", PassGreen);
                        AddMetricCard(row.RelativeItem(), "Assign. Pass Rate", $"{model.OverallAssignmentPassRate}%", $"{model.TotalGradedAssignments} graded", "#0284C7");
                        AddMetricCard(row.RelativeItem(), "Videos Done", model.CompletedVideoProgressRecords.ToString(), "Completed logs", "#6D28D9");
                        AddMetricCard(row.RelativeItem(), "Logins (7d)", model.LoginsLast7Days.ToString(), "Recent auth events", GoldText);
                    });

                    // Major Breakdown Summary
                    if (model.MajorBreakdown.Any())
                    {
                        col.Item().Column(sec =>
                        {
                            sec.Item().PaddingBottom(4).Text("Enrollment Breakdown by Major").FontSize(10).Bold().FontColor(Navy);
                            sec.Item().Table(table =>
                            {
                                table.ColumnsDefinition(c =>
                                {
                                    c.RelativeColumn(2.5f);
                                    c.ConstantColumn(80);
                                    c.ConstantColumn(90);
                                    c.ConstantColumn(80);
                                });

                                AddSimpleHeader(table, "Major / Department", "Courses", "Enrollments", "Share (%)");
                                foreach (var m in model.MajorBreakdown)
                                {
                                    var pct = model.TotalEnrollments > 0
                                        ? (int)Math.Round((double)m.EnrollmentsCount / model.TotalEnrollments * 100)
                                        : 0;
                                    AddSimpleRow(table, m.MajorName, m.CoursesCount.ToString(), m.EnrollmentsCount.ToString(), $"{pct}%");
                                }
                            });
                        });
                    }

                    // Course Performance Table
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text($"Course Performance Breakdown ({model.CourseReports.Count} courses)").FontSize(10).Bold().FontColor(Navy);
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(62);  // Code
                                c.RelativeColumn(2.1f); // Title
                                c.RelativeColumn(1.4f); // Major / Semester
                                c.RelativeColumn(1.3f); // Instructor
                                c.ConstantColumn(58);  // Status
                                c.ConstantColumn(52);  // Enrolled
                                c.ConstantColumn(72);  // Videos
                                c.ConstantColumn(68);  // Quiz Pass
                                c.ConstantColumn(72);  // Assign Pass
                            });

                            table.Header(header =>
                            {
                                foreach (var h in new[] { "Code", "Course Title", "Major / Semester", "Instructor", "Status", "Enrolled", "Videos Done", "Quiz Pass", "Assign. Pass" })
                                {
                                    header.Cell()
                                        .Background(Navy)
                                        .Border(0.5f).BorderColor(Navy)
                                        .PaddingVertical(5).PaddingHorizontal(5)
                                        .Text(h.ToUpperInvariant())
                                        .FontSize(7).Bold().FontColor(Colors.White);
                                }
                            });

                            if (model.CourseReports.Any())
                            {
                                for (int i = 0; i < model.CourseReports.Count; i++)
                                {
                                    var r = model.CourseReports[i];
                                    var bg = i % 2 == 1 ? SoftBg : "#FFFFFF";

                                    table.Cell().Background(bg).Border(0.5f).BorderColor(BorderGray).Padding(4.5f).Text(r.CourseCode).Bold().FontSize(8);
                                    table.Cell().Background(bg).Border(0.5f).BorderColor(BorderGray).Padding(4.5f).Text(r.CourseTitle).FontSize(8);
                                    table.Cell().Background(bg).Border(0.5f).BorderColor(BorderGray).Padding(4.5f).Column(mc =>
                                    {
                                        mc.Item().Text(r.MajorName).FontSize(8);
                                        mc.Item().Text(r.SemesterName).FontSize(7).FontColor(MutedText);
                                    });
                                    table.Cell().Background(bg).Border(0.5f).BorderColor(BorderGray).Padding(4.5f).Text(r.TeacherName).FontSize(8);
                                    table.Cell().Background(bg).Border(0.5f).BorderColor(BorderGray).Padding(4.5f).Text(r.Status.ToString()).FontSize(8);
                                    table.Cell().Background(bg).Border(0.5f).BorderColor(BorderGray).Padding(4.5f).AlignRight().Text(r.EnrolledCount.ToString()).SemiBold().FontSize(8);
                                    table.Cell().Background(bg).Border(0.5f).BorderColor(BorderGray).Padding(4.5f).AlignRight().Text($"{r.CompletedVideoRecordsCount} / {r.VideoLessonsCount}").FontSize(8);
                                    table.Cell().Background(bg).Border(0.5f).BorderColor(BorderGray).Padding(4.5f).AlignRight().Text(
                                        r.QuizSubmissionsCount > 0 ? $"{r.QuizPassRate}% ({r.PassedQuizCount}/{r.QuizSubmissionsCount})" : "N/A").FontSize(8);
                                    table.Cell().Background(bg).Border(0.5f).BorderColor(BorderGray).Padding(4.5f).AlignRight().Text(
                                        r.GradedAssignmentsCount > 0 ? $"{r.AssignmentPassRate}% ({r.PassedAssignmentsCount}/{r.GradedAssignmentsCount})" : "N/A").FontSize(8);
                                }
                            }
                            else
                            {
                                table.Cell().ColumnSpan(9).Padding(12).AlignCenter().Text("No courses match the selected filters.").FontColor(MutedText);
                            }
                        });
                    });
                });

                page.Footer().Element(f => ComposeReportFooter(f, "AUB Digital Academy — Reports & Analytics", generatedUtc));
            });
        }).GeneratePdf();
    }

    // =========================================================================
    // SHARED PDF COMPOSITION HELPERS
    // =========================================================================

    private void ComposeReportHeader(IContainer container, string title, string subtitle, DateTime generatedUtc)
    {
        container.BorderBottom(2).BorderColor(Navy).PaddingBottom(8).Row(row =>
        {
            if (_logoBytes != null)
            {
                row.AutoItem().PaddingRight(10).Height(38).Image(_logoBytes).FitHeight();
            }

            row.RelativeItem().Column(left =>
            {
                left.Item().Text("ACLEDA UNIVERSITY OF BUSINESS — AUB DIGITAL ACADEMY")
                    .FontSize(8).Bold().FontColor(GoldText).LetterSpacing(0.05f);
                left.Item().Text(title).FontSize(13).Bold().FontColor(Navy);
                left.Item().Text(subtitle).FontSize(8).FontColor(MutedText);
            });

            row.AutoItem().AlignRight().AlignMiddle().Column(right =>
            {
                right.Item().AlignRight().Text("OFFICIAL SYSTEM REPORT").FontSize(7.5f).Bold().FontColor(Navy);
                right.Item().AlignRight().Text($"Generated: {generatedUtc:MMM dd, yyyy HH:mm} UTC").FontSize(7.5f).FontColor(MutedText);
            });
        });
    }

    private static void ComposeReportFooter(IContainer container, string leftLabel, DateTime generatedUtc)
    {
        container.BorderTop(0.75f).BorderColor(BorderGray).PaddingTop(5).Row(row =>
        {
            row.RelativeItem().Text($"{leftLabel}  •  {generatedUtc:yyyy-MM-dd HH:mm} UTC").FontSize(7.5f).FontColor(MutedText);
            row.AutoItem().Text(t =>
            {
                t.Span("Page ").FontSize(7.5f).FontColor(MutedText);
                t.CurrentPageNumber().FontSize(7.5f).Bold().FontColor(Navy);
                t.Span(" of ").FontSize(7.5f).FontColor(MutedText);
                t.TotalPages().FontSize(7.5f).Bold().FontColor(Navy);
            });
        });
    }

    private static void AddInfoCell(TableDescriptor grid, string label, string value)
    {
        grid.Cell().Padding(3).Column(c =>
        {
            c.Item().Text(label.ToUpperInvariant()).FontSize(6.5f).Bold().FontColor(MutedText);
            c.Item().Text(value).FontSize(8.5f).Bold().FontColor(SlateText);
        });
    }

    private static void AddTranscriptKpi(IContainer container, string value, string label, string accentColor)
    {
        container
            .Border(0.75f).BorderColor(BorderGray)
            .BorderTop(2.5f).BorderColor(Gold)
            .PaddingVertical(6).PaddingHorizontal(8)
            .AlignCenter()
            .Column(c =>
            {
                c.Item().AlignCenter().Text(value).FontSize(12).Bold().FontColor(accentColor);
                c.Item().AlignCenter().Text(label.ToUpperInvariant()).FontSize(6.5f).Bold().FontColor(MutedText);
            });
    }

    private static void AddMetricCard(IContainer container, string title, string value, string subtext, string accentColor)
    {
        container
            .Background(SoftBg)
            .Border(0.75f).BorderColor(BorderGray)
            .BorderTop(2.5f).BorderColor(accentColor)
            .Padding(7)
            .Column(c =>
            {
                c.Item().Text(title.ToUpperInvariant()).FontSize(6.5f).Bold().FontColor(MutedText);
                c.Item().PaddingTop(2).Text(value).FontSize(13).Bold().FontColor(accentColor);
                c.Item().Text(subtext).FontSize(7).FontColor(MutedText);
            });
    }

    private static void AddSimpleHeader(TableDescriptor table, params string[] headers)
    {
        table.Header(header =>
        {
            foreach (var h in headers)
            {
                header.Cell()
                    .Background(Navy)
                    .Border(0.5f).BorderColor(Navy)
                    .PaddingVertical(4).PaddingHorizontal(5)
                    .Text(h.ToUpperInvariant())
                    .FontSize(7).Bold().FontColor(Colors.White);
            }
        });
    }

    private static void AddSimpleRow(TableDescriptor table, params string[] values)
    {
        foreach (var v in values)
        {
            table.Cell()
                .Border(0.5f).BorderColor(BorderGray)
                .PaddingVertical(4).PaddingHorizontal(5)
                .Text(v)
                .FontSize(8);
        }
    }
}
