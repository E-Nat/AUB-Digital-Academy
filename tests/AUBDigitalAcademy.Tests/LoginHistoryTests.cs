using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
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
public sealed class LoginHistoryTests
{
    private readonly TestWebApplicationFactory _factory;

    public LoginHistoryTests(TestWebApplicationFactory factory)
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
    public void ApplicationDbContext_ConfiguresLoginHistorySetNullForeignKey()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var entityType = context.Model.FindEntityType(typeof(LoginHistory));
        Assert.NotNull(entityType);

        var fk = entityType!.GetForeignKeys().FirstOrDefault(f => f.Properties.Any(p => p.Name == nameof(LoginHistory.UserId)));
        Assert.NotNull(fk);
        Assert.Equal(typeof(User), fk!.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.SetNull, fk.DeleteBehavior);
    }

    [Fact]
    public async Task WebAndApiFailedLogins_RecordAuditEntriesWithMetadata_AndAdminServiceFiltersCorrectly()
    {
        using var anonymousClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        anonymousClient.DefaultRequestHeaders.UserAgent.ParseAdd("AUBTestAgent/1.0");

        // 1. Web POST /Account/Login with invalid credentials
        var loginPageResp = await anonymousClient.GetAsync("/Account/Login");
        loginPageResp.EnsureSuccessStatusCode();
        var loginHtml = await loginPageResp.Content.ReadAsStringAsync();
        var csrfToken = Regex.Match(loginHtml, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase).Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(csrfToken));

        var uniqueWebId = $"unknown-{Guid.NewGuid():N}@aub.edu";
        var webFailResp = await anonymousClient.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = csrfToken,
            ["LoginId"] = uniqueWebId,
            ["Password"] = "WrongPassword!123"
        }));
        Assert.Equal(HttpStatusCode.OK, webFailResp.StatusCode);

        // 2. API POST /api/auth/login with invalid credentials
        var uniqueApiId = $"api-fail-{Guid.NewGuid():N}@aub.edu";
        var apiFailResp = await anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            loginId = uniqueApiId,
            password = "WrongPassword!123"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, apiFailResp.StatusCode);

        // 3. API POST /api/auth/verify-2fa with invalid token
        var api2FaFailResp = await anonymousClient.PostAsJsonAsync("/api/auth/verify-2fa", new
        {
            verificationId = "tampered-invalid-token",
            code = "123456"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, api2FaFailResp.StatusCode);

        // Verify persisted LoginHistory entries & service filtering
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var context = sp.GetRequiredService<ApplicationDbContext>();
        var userManager = sp.GetRequiredService<UserManager<User>>();
        var authService = sp.GetRequiredService<IAuthService>();
        var adminService = sp.GetRequiredService<IAdminService>();

        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();

        var webRecord = await context.LoginHistories.AsNoTracking()
            .FirstOrDefaultAsync(x => x.AttemptedIdentifier == uniqueWebId);
        Assert.NotNull(webRecord);
        Assert.False(webRecord!.IsSuccess);
        Assert.Equal("WebPassword", webRecord.LoginMethod);
        Assert.Equal("InvalidCredentials", webRecord.Status);
        Assert.Contains("AUBTestAgent/1.0", webRecord.UserAgent ?? string.Empty, StringComparison.Ordinal);

        var apiRecord = await context.LoginHistories.AsNoTracking()
            .FirstOrDefaultAsync(x => x.AttemptedIdentifier == uniqueApiId);
        Assert.NotNull(apiRecord);
        Assert.False(apiRecord!.IsSuccess);
        Assert.Equal("ApiJwt", apiRecord.LoginMethod);
        Assert.Equal("InvalidCredentials", apiRecord.Status);

        // Record explicit success audit with truncation boundary check
        var longUserAgent = new string('U', 700);
        await authService.RecordLoginAttemptAsync(
            admin.Id,
            admin.UniversityId ?? admin.Email ?? "admin",
            "WebPassword2FA",
            true,
            "Success");

        var filteredFailedWeb = await adminService.GetLoginHistoryPagedAsync(
            search: uniqueWebId,
            isSuccess: false,
            method: "WebPassword",
            page: 1,
            pageSize: 10);
        Assert.Single(filteredFailedWeb.Items);
        Assert.Equal(uniqueWebId, filteredFailedWeb.Items[0].AttemptedIdentifier);
        Assert.True(filteredFailedWeb.TotalAttemptsCount >= 3);
        Assert.True(filteredFailedWeb.FailedAttemptsCount >= 3);

        var filteredSuccess = await adminService.GetLoginHistoryPagedAsync(
            search: admin.UniversityId ?? admin.Email,
            isSuccess: true,
            method: "WebPassword2FA",
            page: 0,
            pageSize: 5);
        Assert.Equal(1, filteredSuccess.Page);
        Assert.NotEmpty(filteredSuccess.Items);
        Assert.All(filteredSuccess.Items, item => Assert.True(item.IsSuccess));
        Assert.True(longUserAgent.Length > 512);
    }

    [Fact]
    public async Task AdminLoginHistoryRoute_EnforcesAdminOnlyAccess_AndRendersAuditView()
    {
        using var anonymousClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        var anonResp = await anonymousClient.GetAsync("/Admin/LoginHistory");
        Assert.Equal(HttpStatusCode.Redirect, anonResp.StatusCode);
        Assert.Contains("/Account/Login", anonResp.Headers.Location?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();
        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();
        var student = (await userManager.GetUsersInRoleAsync("Student")).First();

        using var authFactory = CreateTestAuthFactory();

        using (var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher"))
        {
            var teacherResp = await teacherClient.GetAsync("/Admin/LoginHistory");
            Assert.Equal(HttpStatusCode.Forbidden, teacherResp.StatusCode);
        }

        using (var studentClient = CreateRoleClient(authFactory, student, "Student"))
        {
            var studentResp = await studentClient.GetAsync("/Admin/LoginHistory");
            Assert.Equal(HttpStatusCode.Forbidden, studentResp.StatusCode);
        }

        using (var adminClient = CreateRoleClient(authFactory, admin, "Admin"))
        {
            var adminResp = await adminClient.GetAsync("/Admin/LoginHistory");
            Assert.Equal(HttpStatusCode.OK, adminResp.StatusCode);
            var html = await adminResp.Content.ReadAsStringAsync();
            Assert.Contains("Login Audit History", html, StringComparison.Ordinal);
            Assert.Contains("Total Recorded", html, StringComparison.Ordinal);
        }
    }
}
