using System.Net;
using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Models;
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
public sealed class PerformanceAndDecompositionTests
{
    private readonly TestWebApplicationFactory _factory;

    public PerformanceAndDecompositionTests(TestWebApplicationFactory factory)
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

    [Fact]
    public void DecomposedCurriculumAndAdminServices_AreRegisteredAndResolvableFromDi()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;

        Assert.NotNull(sp.GetRequiredService<ICurriculumAuthoringService>());
        Assert.NotNull(sp.GetRequiredService<IQuizService>());
        Assert.NotNull(sp.GetRequiredService<IAssignmentService>());
        Assert.NotNull(sp.GetRequiredService<IStudentLearningService>());
        Assert.NotNull(sp.GetRequiredService<IGradebookService>());
        Assert.NotNull(sp.GetRequiredService<ICurriculumService>());
        Assert.NotNull(sp.GetRequiredService<IAcademicLookupService>());
        Assert.NotNull(sp.GetRequiredService<IAdminService>());
    }

    [Fact]
    public void ApplicationDbContext_DefinesExplicitRestrictForeignKeyOnCourseProgressStudent()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var entityType = context.Model.FindEntityType(typeof(CourseProgress));
        Assert.NotNull(entityType);

        var fk = entityType!.GetForeignKeys()
            .FirstOrDefault(f => f.Properties.Any(p => p.Name == nameof(CourseProgress.StudentId)));
        Assert.NotNull(fk);
        Assert.Equal(typeof(User), fk!.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
    }

    [Fact]
    public async Task EnrollmentService_BatchedLearningActivityQueries_HandleEmptyAndActiveDataCorrectly()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var context = sp.GetRequiredService<ApplicationDbContext>();
        var userManager = sp.GetRequiredService<UserManager<User>>();
        var enrollmentService = sp.GetRequiredService<IEnrollmentService>();

        var student = (await userManager.GetUsersInRoleAsync("Student")).First();
        var courses = await context.Courses.AsNoTracking().Take(3).ToListAsync();
        Assert.NotEmpty(courses);

        // Empty collections return empty sets without throwing or querying unnecessarily
        var emptyCoursesResult = await enrollmentService.GetActiveCourseIdsForStudentAsync(student.Id, Array.Empty<int>());
        Assert.Empty(emptyCoursesResult);

        var emptyStudentsResult = await enrollmentService.GetActiveStudentIdsForCourseAsync(courses[0].Id, Array.Empty<string>());
        Assert.Empty(emptyStudentsResult);

        // Real batched lookups match individual results
        var courseIds = courses.Select(c => c.Id).ToList();
        var activeCourseIds = await enrollmentService.GetActiveCourseIdsForStudentAsync(student.Id, courseIds);
        foreach (var cid in courseIds)
        {
            var expected = await enrollmentService.HasStudentLearningActivityAsync(student.Id, cid);
            Assert.Equal(expected, activeCourseIds.Contains(cid));
        }

        var enrolledStudentIds = await context.Enrollments
            .AsNoTracking()
            .Where(e => e.CourseId == courses[0].Id)
            .Select(e => e.StudentId)
            .Distinct()
            .ToListAsync();

        var activeStudentIds = await enrollmentService.GetActiveStudentIdsForCourseAsync(courses[0].Id, enrolledStudentIds);
        foreach (var sid in enrolledStudentIds)
        {
            var expected = await enrollmentService.HasStudentLearningActivityAsync(sid, courses[0].Id);
            Assert.Equal(expected, activeStudentIds.Contains(sid));
        }
    }

    [Fact]
    public async Task PagedServices_EnforcePageSizeClampingAndAccurateCounts()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var userManager = sp.GetRequiredService<UserManager<User>>();
        var userService = sp.GetRequiredService<IUserService>();
        var courseService = sp.GetRequiredService<ICourseService>();
        var adminService = sp.GetRequiredService<IAdminService>();
        var teacherService = sp.GetRequiredService<ITeacherService>();

        // 1. UserService pagination
        var usersPage1 = await userService.GetUsersPagedAsync(page: 0, pageSize: 2);
        Assert.Equal(1, usersPage1.Page);
        Assert.True(usersPage1.Items.Count <= 2);
        Assert.True(usersPage1.TotalCount >= usersPage1.Items.Count);

        var usersPageOutOfRange = await userService.GetUsersPagedAsync(page: 9999, pageSize: 2);
        Assert.Equal(Math.Max(1, usersPage1.TotalPages), usersPageOutOfRange.Page);

        // 2. CourseService pagination + summary
        var (coursePage, courseSummary) = await courseService.GetCoursesPagedAsync(page: 1, pageSize: 2);
        Assert.Equal(1, coursePage.Page);
        Assert.True(coursePage.Items.Count <= 2);
        Assert.True(courseSummary.TotalCourses >= coursePage.TotalCount);

        // 3. AdminService files pagination & dashboard projection
        var filesPage = await adminService.GetFilesPagedAsync(page: 1, pageSize: 5);
        Assert.Equal(1, filesPage.Page);
        Assert.True(filesPage.Files.Count <= 5);
        Assert.True(filesPage.TotalFilesCount >= filesPage.Files.Count);

        var dashboard = await adminService.GetDashboardAsync(null, "Administrator");
        Assert.NotNull(dashboard);
        Assert.True(dashboard.TotalCourses >= 0);

        // 4. TeacherService grades pagination
        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();
        var gradesPage = await teacherService.GetTeacherGradesPagedAsync(teacher.Id, page: 1, pageSize: 5);
        Assert.Equal(1, gradesPage.Page);
        Assert.True(gradesPage.Items.Count <= 5);
        Assert.True(gradesPage.TotalCount >= gradesPage.Items.Count);
    }

    [Fact]
    public async Task PaginatedViews_Return200WithPaginationAndThemeAccessibleMarkup()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();
        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();

        using var authFactory = CreateTestAuthFactory();

        using (var adminClient = CreateRoleClient(authFactory, admin, "Admin"))
        {
            var dashResp = await adminClient.GetAsync("/Admin/Index");
            Assert.Equal(HttpStatusCode.OK, dashResp.StatusCode);

            var usersResp = await adminClient.GetAsync("/User?page=1&pageSize=2");
            Assert.Equal(HttpStatusCode.OK, usersResp.StatusCode);
            var usersHtml = await usersResp.Content.ReadAsStringAsync();
            Assert.Contains("bg-body", usersHtml, StringComparison.Ordinal);

            var coursesResp = await adminClient.GetAsync("/Academic/Course?page=1&pageSize=2");
            Assert.Equal(HttpStatusCode.OK, coursesResp.StatusCode);
            var coursesHtml = await coursesResp.Content.ReadAsStringAsync();
            Assert.Contains("aria-label=", coursesHtml, StringComparison.Ordinal);

            var filesResp = await adminClient.GetAsync("/Admin/Files?page=1&pageSize=2");
            Assert.Equal(HttpStatusCode.OK, filesResp.StatusCode);
            var filesHtml = await filesResp.Content.ReadAsStringAsync();
            Assert.Contains("bg-body", filesHtml, StringComparison.Ordinal);
        }

        using (var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher"))
        {
            var gradesResp = await teacherClient.GetAsync("/Teacher/Grades?page=1&pageSize=2");
            Assert.Equal(HttpStatusCode.OK, gradesResp.StatusCode);
            var gradesHtml = await gradesResp.Content.ReadAsStringAsync();
            Assert.Contains("bg-body", gradesHtml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AcademicChapterRoute_RendersCurriculumViewDirectlyWithoutStubFile()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();
        var course = await context.Courses.AsNoTracking().FirstAsync();

        using var authFactory = CreateTestAuthFactory();
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");

        var chapterResp = await adminClient.GetAsync($"/Academic/Chapter/{course.Id}");
        Assert.Equal(HttpStatusCode.OK, chapterResp.StatusCode);

        var chapterHtml = await chapterResp.Content.ReadAsStringAsync();
        Assert.Contains(course.Title, chapterHtml, StringComparison.Ordinal);

        var curriculumResp = await adminClient.GetAsync($"/Academic/Curriculum/{course.Id}");
        Assert.Equal(HttpStatusCode.OK, curriculumResp.StatusCode);
    }
}
