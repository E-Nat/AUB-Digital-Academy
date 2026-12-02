using System.Net;
using System.Text;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;
using AUBDigitalAcademy.Tests.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace AUBDigitalAcademy.Tests;

[Collection(TestDatabaseCollection.Name)]
public sealed class PdfReportsTests
{
    private readonly TestWebApplicationFactory _factory;

    public PdfReportsTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private WebApplicationFactory<Program> CreateTestAuthFactory()
    {
        return _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                    options.DefaultScheme = TestAuthHandler.SchemeName;
                    options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
                    options.DefaultForbidScheme = TestAuthHandler.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            });
        });
    }

    private static HttpClient CreateRoleClient(WebApplicationFactory<Program> authFactory, User user, string role)
    {
        var client = authFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, user.Id);
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserNameHeader, user.UserName ?? user.Email ?? user.Id);
        client.DefaultRequestHeaders.Add(TestAuthHandler.RoleHeader, role);
        return client;
    }

    private static void AssertIsValidPdf(byte[] bytes)
    {
        Assert.NotNull(bytes);
        Assert.True(bytes.Length > 500, "Generated PDF should be non-trivial in size.");
        var header = Encoding.ASCII.GetString(bytes, 0, Math.Min(5, bytes.Length));
        Assert.Equal("%PDF-", header);
    }

    [Fact]
    public async Task PdfExportEndpoints_EnforceAuthorization_AndReturnValidPdfDocuments()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = await userManager.FindByEmailAsync("admin@aub.com") ?? throw new InvalidOperationException("admin missing");
        var teacher = await userManager.FindByEmailAsync("teacher@aub.com") ?? throw new InvalidOperationException("teacher missing");
        var ta = await userManager.FindByEmailAsync("ta@aub.com") ?? throw new InvalidOperationException("ta missing");
        var student = await userManager.FindByEmailAsync("student@aub.com") ?? throw new InvalidOperationException("student missing");

        using var anonClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        foreach (var route in new[]
        {
            "/Admin/ExportDashboardPdf",
            "/Admin/ExportReportsPdf",
            $"/Admin/ExportStudentTranscriptPdf/{student.Id}",
            "/Student/ExportTranscriptPdf"
        })
        {
            var anonResp = await anonClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Redirect, anonResp.StatusCode);
            Assert.Contains("/Account/Login", anonResp.Headers.Location?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        }

        using var authFactory = CreateTestAuthFactory();
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");
        using var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher");
        using var taClient = CreateRoleClient(authFactory, ta, "Assistance");
        using var studentClient = CreateRoleClient(authFactory, student, "Student");

        // Admin-only PDF endpoints
        string[] adminPdfRoutes =
        {
            "/Admin/ExportDashboardPdf",
            "/Admin/ExportReportsPdf",
            $"/Admin/ExportStudentTranscriptPdf/{student.Id}"
        };

        foreach (var route in adminPdfRoutes)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await teacherClient.GetAsync(route)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await taClient.GetAsync(route)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await studentClient.GetAsync(route)).StatusCode);

            var resp = await adminClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Equal("application/pdf", resp.Content.Headers.ContentType?.MediaType);
            AssertIsValidPdf(await resp.Content.ReadAsByteArrayAsync());
        }

        // Student Transcript PDF endpoint
        Assert.Equal(HttpStatusCode.Forbidden, (await teacherClient.GetAsync("/Student/ExportTranscriptPdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await taClient.GetAsync("/Student/ExportTranscriptPdf")).StatusCode);

        var studentPdfResp = await studentClient.GetAsync("/Student/ExportTranscriptPdf");
        Assert.Equal(HttpStatusCode.OK, studentPdfResp.StatusCode);
        Assert.Equal("application/pdf", studentPdfResp.Content.Headers.ContentType?.MediaType);
        AssertIsValidPdf(await studentPdfResp.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public void PdfReportService_GeneratesValidPdfs_WithTranscriptAndAnalyticsData()
    {
        using var scope = _factory.Services.CreateScope();
        var pdfService = scope.ServiceProvider.GetRequiredService<IPdfReportService>();

        var transcriptModel = new StudentTranscriptViewModel
        {
            StudentId = "stu-1",
            StudentName = "Jane Doe",
            UniversityId = "STU001",
            StudentEmail = "student@aub.com",
            DateOfBirth = new DateTime(2004, 5, 18),
            YearOfStudy = 3,
            PrimaryMajor = "Computer Science",
            EnrolledCoursesCount = 2,
            PendingReleaseCount = 0,
            Records = new List<StudentTranscriptRowViewModel>
            {
                new()
                {
                    FinalGradeId = 1,
                    CourseId = 1,
                    CourseCode = "CS301",
                    CourseTitle = "Enterprise Software Engineering",
                    SemesterName = "Spring 2026",
                    MajorName = "Computer Science",
                    InstructorName = "John Smith",
                    Score = 91,
                    MaxScore = 100,
                    Percentage = 91,
                    IsPassed = true,
                    Remarks = "Outstanding coursework"
                }
            }
        };

        AssertIsValidPdf(pdfService.GenerateTranscriptPdf(transcriptModel));
        AssertIsValidPdf(pdfService.GenerateDashboardReportPdf(new AdminDashboardViewModel
        {
            AdminFullName = "System Admin",
            CurrentSemesterName = "Spring 2026",
            TotalStudents = 25,
            TotalCourses = 8,
            PublishedCourses = 7,
            DraftCourses = 1,
            TotalEnrollments = 40
        }));
        AssertIsValidPdf(pdfService.GenerateAnalyticsReportPdf(new AdminReportsViewModel
        {
            TotalCourses = 8,
            TotalEnrollments = 40,
            OverallQuizPassRate = 85,
            OverallAssignmentPassRate = 90
        }, "Spring 2026", "Computer Science"));
    }
}
