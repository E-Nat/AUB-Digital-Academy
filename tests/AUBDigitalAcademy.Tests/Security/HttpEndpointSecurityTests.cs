using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
using AUBDigitalAcademy.Models.Enums;
using AUBDigitalAcademy.Services.Interfaces;
using AUBDigitalAcademy.Tests.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AUBDigitalAcademy.Tests.Security;

[Collection(TestDatabaseCollection.Name)]
public sealed class HttpEndpointSecurityTests
{
    private readonly TestWebApplicationFactory _factory;

    public HttpEndpointSecurityTests(TestWebApplicationFactory factory)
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

    private static async Task<string> FetchAntiforgeryTokenAsync(HttpClient client, string formPageUrl)
    {
        var response = await client.GetAsync(formPageUrl);
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();

        var match = Regex.Match(
            html,
            @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""",
            RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            throw new InvalidOperationException($"Antiforgery token not found in '{formPageUrl}'.");
        }

        return match.Groups[1].Value;
    }

    [Fact]
    public async Task AccountPages_Return200_AndLoginLoadsJQueryBeforeValidationScripts()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var loginResp = await client.GetAsync("/Account/Login");
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        var loginHtml = await loginResp.Content.ReadAsStringAsync();
        int jqueryIdx = loginHtml.IndexOf("/lib/jquery/dist/jquery.min.js", StringComparison.OrdinalIgnoreCase);
        int validateIdx = loginHtml.IndexOf("/lib/jquery-validation/dist/jquery.validate.min.js", StringComparison.OrdinalIgnoreCase);
        int unobtrusiveIdx = loginHtml.IndexOf("/lib/jquery-validation-unobtrusive/dist/jquery.validate.unobtrusive.min.js", StringComparison.OrdinalIgnoreCase);

        Assert.True(jqueryIdx >= 0, "Login page must include jquery.min.js.");
        Assert.True(validateIdx > jqueryIdx, "jquery.validate.min.js must load after jquery.min.js.");
        Assert.True(unobtrusiveIdx > validateIdx, "jquery.validate.unobtrusive.min.js must load after jquery.validate.min.js.");

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Account/Register")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Account/ForgotPassword")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Account/AccessDenied")).StatusCode);
    }

    [Theory]
    [InlineData("/Admin")]
    [InlineData("/Admin/Files")]
    [InlineData("/User")]
    [InlineData("/Academic/Course")]
    [InlineData("/Teacher/Dashboard")]
    [InlineData("/Student/Dashboard")]
    [InlineData("/Profile")]
    [InlineData("/Notifications")]
    public async Task ProtectedRoutes_RedirectAnonymousUsersToLogin(string path)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.Contains("/Account/Login", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RoleBoundaries_Return403ForUnauthorizedRoles()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var admin = await userManager.FindByEmailAsync("admin@aub.com") ?? throw new InvalidOperationException("admin missing");
        var teacher = await userManager.FindByEmailAsync("teacher@aub.com") ?? throw new InvalidOperationException("teacher missing");
        var ta = await userManager.FindByEmailAsync("ta@aub.com") ?? throw new InvalidOperationException("ta missing");
        var student = await userManager.FindByEmailAsync("student@aub.com") ?? throw new InvalidOperationException("student missing");
        var cs301 = await db.Courses.AsNoTracking().FirstAsync(c => c.Code == "CS301");

        using var authFactory = CreateTestAuthFactory();
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");
        using var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher");
        using var taClient = CreateRoleClient(authFactory, ta, "Assistance");
        using var studentClient = CreateRoleClient(authFactory, student, "Student");

        // Admin-only routes must return 200 for Admin and 403 for Teacher, Assistance, and Student
        string[] adminOnlyGetRoutes =
        {
            "/Admin",
            "/Admin/Files",
            "/User",
            "/User/Create",
            "/Academic/Course",
            "/Academic/CreateCourse",
            $"/Academic/GetCourseAssistantsJson/{cs301.Id}",
            "/Enrollment/Index"
        };

        foreach (var route in adminOnlyGetRoutes)
        {
            var adminResp = await adminClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, adminResp.StatusCode);

            foreach (var nonAdminClient in new[] { teacherClient, taClient, studentClient })
            {
                var forbiddenResp = await nonAdminClient.GetAsync(route);
                Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);
            }
        }

        // Teacher portal routes must deny Students with 403 and allow Teacher/Assistance
        string[] teacherRoutes =
        {
            "/Teacher/Dashboard",
            "/Teacher/Courses",
            "/Teacher/Assignments",
            "/Teacher/Quizzes",
            "/Teacher/Books",
            "/Teacher/Grades"
        };

        foreach (var route in teacherRoutes)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await studentClient.GetAsync(route)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await teacherClient.GetAsync(route)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await taClient.GetAsync("/Teacher/Dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await studentClient.GetAsync("/Student/Dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await studentClient.GetAsync("/Student/Courses")).StatusCode);
    }

    [Fact]
    public async Task CrossTeacherAndUnenrolledStudentIdorRequests_AreBlockedWith403()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var teacherA = await userManager.FindByEmailAsync("teacher@aub.com") ?? throw new InvalidOperationException("teacher missing");
        var studentA = await userManager.FindByEmailAsync("student@aub.com") ?? throw new InvalidOperationException("student missing");
        var cs301 = await db.Courses.AsNoTracking().FirstAsync(c => c.Code == "CS301");
        var major = await db.Majors.AsNoTracking().FirstAsync();
        var semester = await db.Semesters.AsNoTracking().FirstAsync();

        var teacherB = new User
        {
            UserName = $"http_tchb_{suffix}@aub.com",
            Email = $"http_tchb_{suffix}@aub.com",
            UniversityId = $"HTCHB_{suffix}",
            FullName = "HTTP Teacher B",
            IsActive = true,
            IsTelegramVerified = true
        };
        var createTeacherB = await userManager.CreateAsync(teacherB, "TeacherB@123");
        Assert.True(createTeacherB.Succeeded);
        await userManager.AddToRoleAsync(teacherB, "Teacher");

        var teacherBCourse = new Course
        {
            Code = $"HTB_{suffix}",
            Title = "Teacher B Private Course",
            MajorId = major.Id,
            SemesterId = semester.Id,
            TeacherId = teacherB.Id,
            Status = CourseStatus.Published,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.Courses.Add(teacherBCourse);
        await db.SaveChangesAsync();

        var bChapter = new Chapter
        {
            CourseId = teacherBCourse.Id,
            Title = "Private Chapter",
            Position = 1
        };
        db.Chapters.Add(bChapter);
        await db.SaveChangesAsync();

        var bItem = new CourseItem
        {
            ChapterId = bChapter.Id,
            Title = "Private Lesson",
            Type = ItemType.Lesson,
            Position = 1
        };
        db.CourseItems.Add(bItem);
        await db.SaveChangesAsync();

        db.Lessons.Add(new Lesson
        {
            CourseItemId = bItem.Id,
            ContentHtml = "<p>Confidential</p>"
        });
        await db.SaveChangesAsync();

        try
        {
            using var authFactory = CreateTestAuthFactory();
            using var teacherBClient = CreateRoleClient(authFactory, teacherB, "Teacher");
            using var studentAClient = CreateRoleClient(authFactory, studentA, "Student");

            // Teacher B cannot access Teacher A's course (CS301) in AcademicController or TeacherController
            Assert.Equal(HttpStatusCode.Forbidden, (await teacherBClient.GetAsync($"/Academic/Curriculum/{cs301.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await teacherBClient.GetAsync($"/Academic/GetCourseJson/{cs301.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await teacherBClient.GetAsync($"/Academic/GetCourseModulesJson?courseId={cs301.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await teacherBClient.GetAsync($"/Teacher/Course/{cs301.Id}/StudentVideoProgress?studentId={Uri.EscapeDataString(studentA.Id)}")).StatusCode);

            // Teacher B POST to AcademicController.CreateModule targeting CS301 with valid antiforgery token -> 403 Forbidden
            var csrfToken = await FetchAntiforgeryTokenAsync(teacherBClient, "/Profile");
            using var createModuleForm = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = csrfToken,
                ["CourseId"] = cs301.Id.ToString(),
                ["Title"] = "IDOR Injected Module",
                ["Position"] = "99"
            });
            var postIdorResp = await teacherBClient.PostAsync("/Academic/CreateModule", createModuleForm);
            Assert.Equal(HttpStatusCode.Forbidden, postIdorResp.StatusCode);

            // Teacher B cannot assign TAs (Admin-only) even to their own course -> 403 Forbidden
            using var assignTaForm = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = csrfToken,
                ["courseId"] = teacherBCourse.Id.ToString(),
                ["assistantId"] = teacherA.Id
            });
            var postTaResp = await teacherBClient.PostAsync("/Academic/AssignCourseAssistant", assignTaForm);
            Assert.Equal(HttpStatusCode.Forbidden, postTaResp.StatusCode);

            // Unenrolled Student A cannot access Teacher B's published course or lesson
            Assert.Equal(HttpStatusCode.Forbidden, (await studentAClient.GetAsync($"/Student/Course/{teacherBCourse.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await studentAClient.GetAsync($"/Student/Course/{teacherBCourse.Id}/Lesson/{bItem.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await studentAClient.GetAsync($"/Student/Lesson/{bItem.Id}")).StatusCode);
        }
        finally
        {
            await db.Lessons.Where(l => l.CourseItem.Chapter.CourseId == teacherBCourse.Id).ExecuteDeleteAsync();
            await db.CourseItems.Where(ci => ci.Chapter.CourseId == teacherBCourse.Id).ExecuteDeleteAsync();
            await db.Chapters.Where(ch => ch.CourseId == teacherBCourse.Id).ExecuteDeleteAsync();
            await db.Courses.Where(c => c.Id == teacherBCourse.Id).ExecuteDeleteAsync();
            var trackedTeacherB = await userManager.FindByIdAsync(teacherB.Id);
            if (trackedTeacherB != null)
            {
                await userManager.DeleteAsync(trackedTeacherB);
            }
        }
    }

    [Fact]
    public async Task ApiEndpoints_EnforceJwtAuthSecurityStampAndEnumerationProtection()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();

        var student = await userManager.FindByEmailAsync("student@aub.com") ?? throw new InvalidOperationException("student missing");
        var jwtResult = authService.GenerateJwtToken(student, "Student");
        Assert.NotNull(jwtResult);

        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // 1. Invalid credentials -> 401; missing payload -> 400
        var badLogin = await client.PostAsJsonAsync("/api/Auth/login", new { loginId = "student@aub.com", password = "WrongPassword!" });
        Assert.Equal(HttpStatusCode.Unauthorized, badLogin.StatusCode);

        var emptyLogin = await client.PostAsJsonAsync("/api/Auth/login", new { loginId = "", password = "" });
        Assert.Equal(HttpStatusCode.BadRequest, emptyLogin.StatusCode);

        // 2. Unknown user forgot-password returns uniform 200 OK (no user enumeration)
        var forgotResp = await client.PostAsJsonAsync("/api/Auth/forgot-password", new { loginId = $"nobody_{Guid.NewGuid():N}@aub.com" });
        Assert.Equal(HttpStatusCode.OK, forgotResp.StatusCode);

        // 3. Invalid Bearer token -> 401 Unauthorized
        using var invalidBearerReq = new HttpRequestMessage(HttpMethod.Get, "/api/Notification/UnreadCount");
        invalidBearerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not.a.valid.jwt");
        var invalidBearerResp = await client.SendAsync(invalidBearerReq);
        Assert.Equal(HttpStatusCode.Unauthorized, invalidBearerResp.StatusCode);

        // 4. Valid Bearer token -> 200 OK
        using var validBearerReq = new HttpRequestMessage(HttpMethod.Get, "/api/Notification/UnreadCount");
        validBearerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwtResult!.Token);
        var validBearerResp = await client.SendAsync(validBearerReq);
        Assert.Equal(HttpStatusCode.OK, validBearerResp.StatusCode);

        // 5. After SecurityStamp rotation -> previously valid Bearer token is rejected with 401
        using (var rotateScope = _factory.Services.CreateScope())
        {
            var rotateUserManager = rotateScope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var freshStudent = await rotateUserManager.FindByEmailAsync("student@aub.com")
                ?? throw new InvalidOperationException("student missing");
            var stampRes = await rotateUserManager.UpdateSecurityStampAsync(freshStudent);
            Assert.True(stampRes.Succeeded, string.Join(", ", stampRes.Errors.Select(e => e.Description)));
        }

        using var staleBearerReq = new HttpRequestMessage(HttpMethod.Get, "/api/Notification/UnreadCount");
        staleBearerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwtResult.Token);
        var staleBearerResp = await client.SendAsync(staleBearerReq);
        Assert.Equal(HttpStatusCode.Unauthorized, staleBearerResp.StatusCode);
    }

    [Fact]
    public async Task SiteJsNotificationRendering_UsesSafeDomApis_AndHomeIndexReturns200()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var homeResp = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, homeResp.StatusCode);

        var siteJsResp = await client.GetAsync("/js/site.js");
        Assert.Equal(HttpStatusCode.OK, siteJsResp.StatusCode);
        var siteJs = await siteJsResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("item.innerHTML", siteJs, StringComparison.Ordinal);
        Assert.DoesNotContain("container.innerHTML", siteJs, StringComparison.Ordinal);
        Assert.Contains("getSafeNotificationUrl", siteJs, StringComparison.Ordinal);
        Assert.Contains("titleEl.textContent", siteJs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AdminTeachers_RendersDedicatedViewAndEnforcesRole_AndUserIndexSupportsDarkMode()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();
        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();

        using var authFactory = CreateTestAuthFactory();
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");
        using var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher");

        // 1. Non-Admin -> 403 Forbidden
        var forbiddenResp = await teacherClient.GetAsync("/Admin/Teachers");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        // 2. Admin -> 200 OK directly at /Admin/Teachers (no redirect to /User)
        var teachersResp = await adminClient.GetAsync("/Admin/Teachers");
        Assert.Equal(HttpStatusCode.OK, teachersResp.StatusCode);
        var teachersHtml = await teachersResp.Content.ReadAsStringAsync();
        Assert.Contains("Teacher Management", teachersHtml, StringComparison.Ordinal);
        Assert.Contains("Faculty &amp; Teaching Operations", teachersHtml, StringComparison.Ordinal);
        Assert.Contains("Assigned Courses", teachersHtml, StringComparison.Ordinal);

        // 3. User Management view has dark-mode overrides for stat cards & tabs
        var usersResp = await adminClient.GetAsync("/User?role=Teacher");
        Assert.Equal(HttpStatusCode.OK, usersResp.StatusCode);
        var usersHtml = await usersResp.Content.ReadAsStringAsync();
        Assert.Contains("[data-bs-theme=\"dark\"] .user-kpi-blue", usersHtml, StringComparison.Ordinal);
        Assert.Contains("[data-bs-theme=\"dark\"] .user-nav-tabs .nav-link.active", usersHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EnrollmentIndex_RendersCombinedStudentSearchCombobox_AndViewToggle()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();

        using var authFactory = CreateTestAuthFactory();
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");

        var resp = await adminClient.GetAsync("/Enrollment/Index");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var html = await resp.Content.ReadAsStringAsync();
        Assert.Contains("id=\"studentCombobox\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"studentSearchInput\"", html, StringComparison.Ordinal);
        Assert.Contains("enrollGridViewBtn", html, StringComparison.Ordinal);
        Assert.Contains("enrollListViewBtn", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AdminAcademic_RendersDedicatedOverviewAndEnforcesRole()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();
        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();

        using var authFactory = CreateTestAuthFactory();
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");
        using var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher");

        var forbiddenResp = await teacherClient.GetAsync("/Admin/Academic");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        var academicResp = await adminClient.GetAsync("/Admin/Academic");
        Assert.Equal(HttpStatusCode.OK, academicResp.StatusCode);
        var html = await academicResp.Content.ReadAsStringAsync();
        Assert.Contains("Academic Management", html, StringComparison.Ordinal);
        Assert.Contains("Institutional Structure", html, StringComparison.Ordinal);
        Assert.Contains("Academic Categories", html, StringComparison.Ordinal);
        Assert.Contains("Degree Majors", html, StringComparison.Ordinal);
        Assert.Contains("Course Curriculum Directory", html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"/Admin/Dashboard\" class=\"admin-nav-item active\"", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/Admin/Academic\" class=\"admin-nav-item active\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AdminExams_RendersDedicatedViewAndEnforcesRole()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();
        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();

        using var authFactory = CreateTestAuthFactory();
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");
        using var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher");

        var forbiddenResp = await teacherClient.GetAsync("/Admin/Exams");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        var examsResp = await adminClient.GetAsync("/Admin/Exams");
        Assert.Equal(HttpStatusCode.OK, examsResp.StatusCode);
        var html = await examsResp.Content.ReadAsStringAsync();
        Assert.Contains("Exam &amp; Quiz Management", html, StringComparison.Ordinal);
        Assert.Contains("Question Bank", html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"/Admin/Dashboard\" class=\"admin-nav-item active\"", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/Admin/Exams\" class=\"admin-nav-item active\"", html, StringComparison.Ordinal);
    }
}
