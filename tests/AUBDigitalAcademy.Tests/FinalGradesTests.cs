using System.Net;
using System.Text.RegularExpressions;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Models.ViewModels;
using AUBDigitalAcademy.Services.Interfaces;
using AUBDigitalAcademy.Tests.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AUBDigitalAcademy.Tests;

[Collection(TestDatabaseCollection.Name)]
public sealed class FinalGradesTests
{
    private readonly TestWebApplicationFactory _factory;

    public FinalGradesTests(TestWebApplicationFactory factory)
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

    private static async Task<string> FetchAntiforgeryTokenAsync(HttpClient client, string formUrl)
    {
        var resp = await client.GetAsync(formUrl);
        resp.EnsureSuccessStatusCode();
        var html = await resp.Content.ReadAsStringAsync();
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase);
        Assert.True(match.Success, $"Antiforgery token missing on {formUrl}");
        return match.Groups[1].Value;
    }

    [Fact]
    public async Task FinalGradesRoutes_EnforceRoleAuthorizationBoundaries()
    {
        using var anonClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        foreach (var route in new[] { "/Admin/FinalGrades", "/Teacher/FinalGrades", "/Student/Transcript" })
        {
            var anonResp = await anonClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Redirect, anonResp.StatusCode);
            Assert.Contains("/Account/Login", anonResp.Headers.Location?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        }

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = await userManager.FindByEmailAsync("admin@aub.com") ?? throw new InvalidOperationException("admin missing");
        var teacher = await userManager.FindByEmailAsync("teacher@aub.com") ?? throw new InvalidOperationException("teacher missing");
        var ta = await userManager.FindByEmailAsync("ta@aub.com") ?? throw new InvalidOperationException("ta missing");
        var student = await userManager.FindByEmailAsync("student@aub.com") ?? throw new InvalidOperationException("student missing");

        using var authFactory = CreateTestAuthFactory();
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");
        using var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher");
        using var taClient = CreateRoleClient(authFactory, ta, "Assistance");
        using var studentClient = CreateRoleClient(authFactory, student, "Student");

        // Admin-only routes
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/Admin/FinalGrades")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/Admin/StudentTranscript/{student.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teacherClient.GetAsync("/Admin/FinalGrades")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teacherClient.GetAsync($"/Admin/StudentTranscript/{student.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await taClient.GetAsync("/Admin/FinalGrades")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await taClient.GetAsync($"/Admin/StudentTranscript/{student.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await studentClient.GetAsync("/Admin/FinalGrades")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await studentClient.GetAsync($"/Admin/StudentTranscript/{student.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teacherClient.GetAsync("/Admin/ExportFinalGradesCsv")).StatusCode);

        // Faculty routes
        Assert.Equal(HttpStatusCode.OK, (await teacherClient.GetAsync("/Teacher/FinalGrades")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await taClient.GetAsync("/Teacher/FinalGrades")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await studentClient.GetAsync("/Teacher/FinalGrades")).StatusCode);

        // Student Transcript route
        Assert.Equal(HttpStatusCode.OK, (await studentClient.GetAsync("/Student/Transcript")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await teacherClient.GetAsync("/Student/Transcript")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await taClient.GetAsync("/Student/Transcript")).StatusCode);
    }

    [Fact]
    public async Task FinalGrades_EndToEndDraftPublishTranscriptTaCanGradeAndIdorProtection_WorkCorrectly()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var context = sp.GetRequiredService<ApplicationDbContext>();
        var userManager = sp.GetRequiredService<UserManager<User>>();
        var finalGradeService = sp.GetRequiredService<IFinalGradeService>();

        var admin = await userManager.FindByEmailAsync("admin@aub.com") ?? throw new InvalidOperationException("admin missing");
        var teacherA = await userManager.FindByEmailAsync("teacher@aub.com") ?? throw new InvalidOperationException("teacher missing");
        var major = await context.Majors.AsNoTracking().FirstAsync();
        var semester = await context.Semesters.AsNoTracking().FirstAsync();

        var teacherB = new User
        {
            UserName = $"fg_tchb_{suffix}@aub.com",
            Email = $"fg_tchb_{suffix}@aub.com",
            UniversityId = $"FGTCHB_{suffix}",
            FullName = "FG Teacher B",
            IsActive = true,
            IsTelegramVerified = true
        };
        Assert.True((await userManager.CreateAsync(teacherB, "TeacherB@123")).Succeeded);
        await userManager.AddToRoleAsync(teacherB, "Teacher");

        var taViewOnly = new User
        {
            UserName = $"fg_ta_{suffix}@aub.com",
            Email = $"fg_ta_{suffix}@aub.com",
            UniversityId = $"FGTA_{suffix}",
            FullName = "FG ViewOnly TA",
            IsActive = true,
            IsTelegramVerified = true
        };
        Assert.True((await userManager.CreateAsync(taViewOnly, "TaPass@123")).Succeeded);
        await userManager.AddToRoleAsync(taViewOnly, "Assistance");

        var student = new User
        {
            UserName = $"fg_stu_{suffix}@aub.com",
            Email = $"fg_stu_{suffix}@aub.com",
            UniversityId = $"FGSTU_{suffix}",
            FullName = "FG Test Student",
            DateOfBirth = new DateTime(2004, 5, 18),
            YearOfStudy = 3,
            IsActive = true,
            IsTelegramVerified = true
        };
        Assert.True((await userManager.CreateAsync(student, "Student@123")).Succeeded);
        await userManager.AddToRoleAsync(student, "Student");

        var course = new Course
        {
            Code = $"FG_{suffix}",
            Title = "Final Grade Verification Course",
            MajorId = major.Id,
            SemesterId = semester.Id,
            TeacherId = teacherA.Id,
            Status = CourseStatus.Published,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Courses.Add(course);
        await context.SaveChangesAsync();

        context.Enrollments.Add(new Enrollment
        {
            CourseId = course.Id,
            StudentId = student.Id,
            EnrolledAt = DateTime.UtcNow
        });
        context.CourseAssistants.Add(new CourseAssistant
        {
            CourseId = course.Id,
            AssistantId = taViewOnly.Id,
            CanGrade = false,
            AssignedAt = DateTime.UtcNow
        });

        // Seed a graded assignment (80/100) so AutoCalculateDraftGradesAsync has an unweighted assessment average
        var chapter = new Chapter { CourseId = course.Id, Title = "Ch1", Position = 1 };
        context.Chapters.Add(chapter);
        await context.SaveChangesAsync();

        var ci = new CourseItem { ChapterId = chapter.Id, Title = "Midterm Essay", Type = ItemType.Assignment, Position = 1 };
        context.CourseItems.Add(ci);
        await context.SaveChangesAsync();

        var assignment = new Assignment { CourseItemId = ci.Id, Instruction = "Desc", MaxScore = 100 };
        context.Assignments.Add(assignment);
        await context.SaveChangesAsync();

        context.AssignmentSubmissions.Add(new AssignmentSubmission
        {
            AssignmentId = assignment.Id,
            StudentId = student.Id,
            AttemptNumber = 1,
            IsLatest = true,
            Status = SubmissionStatus.Graded,
            Score = 80,
            SubmittedAt = DateTime.UtcNow.AddDays(-1),
            GradedAt = DateTime.UtcNow,
            GradedById = teacherA.Id
        });
        await context.SaveChangesAsync();

        using var authFactory = CreateTestAuthFactory();
        using var teacherAClient = CreateRoleClient(authFactory, teacherA, "Teacher");
        using var teacherBClient = CreateRoleClient(authFactory, teacherB, "Teacher");
        using var taViewClient = CreateRoleClient(authFactory, taViewOnly, "Assistance");
        using var studentClient = CreateRoleClient(authFactory, student, "Student");
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");

        // 1. Cross-teacher IDOR blocked with 403
        Assert.Equal(HttpStatusCode.Forbidden, (await teacherBClient.GetAsync($"/Teacher/FinalGrades/{course.Id}")).StatusCode);

        // 2. View-only TA can view roster (with View Only badge) but cannot POST SaveFinalGrade (403)
        var taViewResp = await taViewClient.GetAsync($"/Teacher/FinalGrades/{course.Id}");
        Assert.Equal(HttpStatusCode.OK, taViewResp.StatusCode);
        var taHtml = await taViewResp.Content.ReadAsStringAsync();
        Assert.Contains("View Only", taHtml, StringComparison.Ordinal);

        var taToken = await FetchAntiforgeryTokenAsync(taViewClient, "/Teacher/Courses");
        var taSaveResp = await taViewClient.PostAsync("/Teacher/SaveFinalGrade", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = taToken,
            ["CourseId"] = course.Id.ToString(),
            ["StudentId"] = student.Id,
            ["Score"] = "90",
            ["MaxScore"] = "100",
            ["IsPublished"] = "true"
        }));
        Assert.Equal(HttpStatusCode.Forbidden, taSaveResp.StatusCode);

        // 3. Auto-calculate draft grade (80/100, IsPublished = false)
        var calcResult = await finalGradeService.AutoCalculateDraftGradesAsync(course.Id, teacherA.Id, isAdmin: false);
        Assert.True(calcResult.Success);

        var draftTranscript = await finalGradeService.GetStudentTranscriptAsync(student.Id);
        Assert.Equal(0, draftTranscript.ReleasedGradesCount);
        Assert.Equal(1, draftTranscript.PendingReleaseCount);

        var studentTranscriptBeforeResp = await studentClient.GetAsync("/Student/Transcript");
        Assert.Equal(HttpStatusCode.OK, studentTranscriptBeforeResp.StatusCode);
        var beforeHtml = await studentTranscriptBeforeResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(course.Code, beforeHtml, StringComparison.Ordinal);

        // 4. Reject invalid score (> MaxScore) and unenrolled student
        var invalidScore = await finalGradeService.SaveFinalGradeAsync(new SaveFinalGradeInputModel
        {
            CourseId = course.Id,
            StudentId = student.Id,
            Score = 105,
            MaxScore = 100
        }, teacherA.Id, isAdmin: false);
        Assert.False(invalidScore.Success);

        var unenrolledSave = await finalGradeService.SaveFinalGradeAsync(new SaveFinalGradeInputModel
        {
            CourseId = course.Id,
            StudentId = teacherB.Id,
            Score = 70,
            MaxScore = 100
        }, teacherA.Id, isAdmin: false);
        Assert.False(unenrolledSave.Success);

        // 5. Teacher saves & publishes final grade via HTTP POST
        var teacherToken = await FetchAntiforgeryTokenAsync(teacherAClient, $"/Teacher/FinalGrades/{course.Id}");
        var publishPostResp = await teacherAClient.PostAsync("/Teacher/SaveFinalGrade", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = teacherToken,
            ["CourseId"] = course.Id.ToString(),
            ["StudentId"] = student.Id,
            ["Score"] = "84.5",
            ["MaxScore"] = "100",
            ["Remarks"] = "Strong final performance",
            ["IsPublished"] = "true"
        }));
        Assert.Equal(HttpStatusCode.Redirect, publishPostResp.StatusCode);

        // 6. Verify student transcript displays published final grade, pass status, and notification
        var publishedTranscript = await finalGradeService.GetStudentTranscriptAsync(student.Id);
        Assert.Equal(1, publishedTranscript.ReleasedGradesCount);
        Assert.Equal(1, publishedTranscript.PassedCoursesCount);
        Assert.Equal(84.5, publishedTranscript.Records[0].Score);
        Assert.True(publishedTranscript.Records[0].IsPassed);

        var studentTranscriptAfterResp = await studentClient.GetAsync("/Student/Transcript");
        Assert.Equal(HttpStatusCode.OK, studentTranscriptAfterResp.StatusCode);
        var afterHtml = await studentTranscriptAfterResp.Content.ReadAsStringAsync();
        Assert.Contains(course.Code, afterHtml, StringComparison.Ordinal);
        Assert.Contains("84.5 / 100", afterHtml, StringComparison.Ordinal);
        Assert.Contains("PASSED", afterHtml, StringComparison.Ordinal);
        Assert.Contains("May 18, 2004", afterHtml, StringComparison.Ordinal);
        Assert.Contains("Year 3", afterHtml, StringComparison.Ordinal);
        Assert.Contains("logo.png", afterHtml, StringComparison.Ordinal);
        Assert.Contains("honor-medal-emblem", afterHtml, StringComparison.Ordinal);
        Assert.Contains("transcript-border-inner", afterHtml, StringComparison.Ordinal);

        // Admin printable transcript for this student renders the same official transcript
        var adminTranscriptResp = await adminClient.GetAsync($"/Admin/StudentTranscript/{student.Id}");
        Assert.Equal(HttpStatusCode.OK, adminTranscriptResp.StatusCode);
        var adminTranscriptHtml = await adminTranscriptResp.Content.ReadAsStringAsync();
        Assert.Contains(student.FullName, adminTranscriptHtml, StringComparison.Ordinal);
        Assert.Contains(course.Code, adminTranscriptHtml, StringComparison.Ordinal);
        Assert.Contains("May 18, 2004", adminTranscriptHtml, StringComparison.Ordinal);
        Assert.Contains("Year 3", adminTranscriptHtml, StringComparison.Ordinal);
        Assert.Contains("Official Academic Transcript", adminTranscriptHtml, StringComparison.Ordinal);

        var notif = await context.Notifications
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.UserId == student.Id &&
                                      n.Type == NotificationType.GradeReleased &&
                                      n.TargetUrl == "/Student/Transcript");
        Assert.NotNull(notif);

        // 7. Admin cross-course FinalGrades & CSV export include the record
        var adminResp = await adminClient.GetAsync($"/Admin/FinalGrades?courseId={course.Id}");
        Assert.Equal(HttpStatusCode.OK, adminResp.StatusCode);
        var adminHtml = await adminResp.Content.ReadAsStringAsync();
        Assert.Contains(course.Code, adminHtml, StringComparison.Ordinal);

        var csvResp = await adminClient.GetAsync($"/Admin/ExportFinalGradesCsv?courseId={course.Id}");
        Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
        Assert.Equal("text/csv", csvResp.Content.Headers.ContentType?.MediaType);
        var csv = await csvResp.Content.ReadAsStringAsync();
        Assert.Contains(course.Code, csv, StringComparison.Ordinal);
        Assert.Contains("84.5", csv, StringComparison.Ordinal);
    }
}
