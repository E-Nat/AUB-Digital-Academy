using System.Net;
using System.Net.Http.Json;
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
public sealed class AdminOperationsTests
{
    private readonly TestWebApplicationFactory _factory;

    public AdminOperationsTests(TestWebApplicationFactory factory)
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

    private static string ExtractAntiForgeryToken(string html)
    {
        return Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase)
            .Groups[1].Value;
    }

    [Fact]
    public async Task SixAdminRoutes_EnforceAdminOnlyAuthorization_AndRenderRealViews()
    {
        var routes = new (string Path, string ExpectedHeading)[]
        {
            ("/Admin/Reports", "Reports &amp; Analytics"),
            ("/Admin/Settings", "System Settings &amp; Lookups"),
            ("/Admin/Schedule", "Academic Schedule"),
            ("/Admin/Payments", "Fee Payments"),
            ("/Admin/Invoices", "Billing &amp; Invoices"),
            ("/Admin/Payroll", "Teacher &amp; TA Payroll")
        };

        using var anonymousClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        foreach (var (path, _) in routes)
        {
            var anonResp = await anonymousClient.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, anonResp.StatusCode);
            Assert.Contains("/Account/Login", anonResp.Headers.Location?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        }

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();
        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();
        var student = (await userManager.GetUsersInRoleAsync("Student")).First();

        using var authFactory = CreateTestAuthFactory();
        using var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher");
        using var studentClient = CreateRoleClient(authFactory, student, "Student");
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");

        foreach (var (path, expectedHeading) in routes)
        {
            var teacherResp = await teacherClient.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, teacherResp.StatusCode);

            var studentResp = await studentClient.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, studentResp.StatusCode);

            var adminResp = await adminClient.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, adminResp.StatusCode);

            var html = await adminResp.Content.ReadAsStringAsync();
            Assert.Contains(expectedHeading, html, StringComparison.Ordinal);
            Assert.DoesNotContain("Under Active Development", html, StringComparison.OrdinalIgnoreCase);
        }

        var csvResp = await adminClient.GetAsync("/Admin/ExportReportsCsv");
        Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
        Assert.Equal("text/csv", csvResp.Content.Headers.ContentType?.MediaType);
        var csv = await csvResp.Content.ReadAsStringAsync();
        Assert.Contains("CourseCode,CourseTitle", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SettingsAndLookups_SeedToggleAddAndHttpUpdateWork()
    {
        using var scope = _factory.Services.CreateScope();
        var opsService = scope.ServiceProvider.GetRequiredService<IAdminOperationsService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();

        var initial = await opsService.GetSettingsAsync();
        Assert.Contains(initial.Lookups, l => l.GroupName == "ItemTypes");
        Assert.Contains(initial.Lookups, l => l.GroupName == "ViewAnswerType");

        var customCode = $"CUSTOM_{Guid.NewGuid():N}"[..16].ToUpperInvariant();
        var addRes = await opsService.AddLookupItemAsync("ItemTypes", customCode, "Custom Guide", "Test item type");
        Assert.True(addRes.Success);
        Assert.NotNull(addRes.EntityId);

        var dupRes = await opsService.AddLookupItemAsync("ItemTypes", customCode, "Dup", null);
        Assert.False(dupRes.Success);

        var toggleRes = await opsService.ToggleLookupItemAsync(addRes.EntityId!.Value);
        Assert.True(toggleRes.Success);

        // Clean up custom lookup after HTTP Settings POST check
        using var authFactory = CreateTestAuthFactory();
        using var adminClient = CreateRoleClient(authFactory, admin, "Admin");

        var settingsPage = await adminClient.GetAsync("/Admin/Settings");
        settingsPage.EnsureSuccessStatusCode();
        var token = ExtractAntiForgeryToken(await settingsPage.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrEmpty(token));

        var postResp = await adminClient.PostAsync("/Admin/UpdateSettings", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["InstitutionName"] = "AUB Digital Academy",
            ["SupportEmail"] = "support@aub.edu",
            ["DefaultQuizMaxAttempts"] = "4",
            ["DefaultPassThresholdPercent"] = "60",
            ["AllowStudentSelfRegistration"] = "true",
            ["MaintenanceBannerText"] = ""
        }));
        Assert.Equal(HttpStatusCode.Redirect, postResp.StatusCode);

        var updated = await opsService.GetSettingsAsync();
        Assert.Equal(4, updated.DefaultQuizMaxAttempts);
        Assert.Equal(60, updated.DefaultPassThresholdPercent);

        // Restore defaults and remove synthetic lookup row
        await opsService.UpdateSettingsAsync(new AdminSettingsViewModel
        {
            InstitutionName = "AUB Digital Academy",
            SupportEmail = "support@aub.edu",
            DefaultQuizMaxAttempts = 3,
            DefaultPassThresholdPercent = 50,
            AllowStudentSelfRegistration = true
        }, admin.Id);

        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var row = await db.SystemLookupItems.FindAsync(addRes.EntityId.Value);
        if (row != null)
        {
            db.SystemLookupItems.Remove(row);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task ScheduleLifecycle_ValidatesTimesAndSupportsCrud()
    {
        using var scope = _factory.Services.CreateScope();
        var opsService = scope.ServiceProvider.GetRequiredService<IAdminOperationsService>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var course = await db.Courses.FirstAsync();

        var invalidRes = await opsService.CreateScheduleSessionAsync(new CreateScheduleInputModel
        {
            CourseId = course.Id,
            SessionType = ScheduleSessionType.Lecture,
            DayOfWeek = DayOfWeek.Wednesday,
            StartTime = new TimeSpan(10, 0, 0),
            EndTime = new TimeSpan(9, 0, 0),
            RoomOrLink = "Room A-101"
        });
        Assert.False(invalidRes.Success);

        var roomTag = $"Room-{Guid.NewGuid():N}"[..14];
        var createRes = await opsService.CreateScheduleSessionAsync(new CreateScheduleInputModel
        {
            CourseId = course.Id,
            SessionType = ScheduleSessionType.Lab,
            DayOfWeek = DayOfWeek.Friday,
            StartTime = new TimeSpan(14, 0, 0),
            EndTime = new TimeSpan(16, 0, 0),
            RoomOrLink = roomTag
        });
        Assert.True(createRes.Success);
        Assert.NotNull(createRes.EntityId);

        var scheduleVm = await opsService.GetScheduleAsync(dayOfWeek: DayOfWeek.Friday, sessionType: ScheduleSessionType.Lab);
        Assert.Contains(scheduleVm.Sessions, s => s.Id == createRes.EntityId && s.RoomOrLink == roomTag && s.IsActive);

        var toggleRes = await opsService.ToggleScheduleSessionAsync(createRes.EntityId!.Value);
        Assert.True(toggleRes.Success);

        var afterToggle = await db.CourseSchedules.AsNoTracking().FirstAsync(s => s.Id == createRes.EntityId.Value);
        Assert.False(afterToggle.IsActive);

        var deleteRes = await opsService.DeleteScheduleSessionAsync(createRes.EntityId.Value);
        Assert.True(deleteRes.Success);
    }

    [Fact]
    public async Task InvoicesAndPayments_SyncInvoiceBalanceAndStatusTransitions()
    {
        using var scope = _factory.Services.CreateScope();
        var opsService = scope.ServiceProvider.GetRequiredService<IAdminOperationsService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();
        var student = (await userManager.GetUsersInRoleAsync("Student")).First();
        var semester = await db.Semesters.FirstAsync();

        var invoiceRes = await opsService.CreateInvoiceAsync(new CreateInvoiceInputModel
        {
            StudentId = student.Id,
            SemesterId = semester.Id,
            Description = $"Test Tuition {Guid.NewGuid():N}",
            AmountDue = 500m,
            DueDate = DateTime.UtcNow.Date.AddDays(30)
        }, admin.Id);
        Assert.True(invoiceRes.Success);
        var invoiceId = invoiceRes.EntityId!.Value;

        // Partial payment -> PartiallyPaid
        var p1 = await opsService.RecordPaymentAsync(new RecordPaymentInputModel
        {
            StudentId = student.Id,
            StudentInvoiceId = invoiceId,
            Amount = 200m,
            Method = PaymentMethod.ABA,
            Status = PaymentStatus.Completed
        }, admin.Id);
        Assert.True(p1.Success);

        var afterP1 = await db.StudentInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
        Assert.Equal(200m, afterP1.AmountPaid);
        Assert.Equal(InvoiceStatus.PartiallyPaid, afterP1.Status);

        // Remaining payment -> Paid
        var p2 = await opsService.RecordPaymentAsync(new RecordPaymentInputModel
        {
            StudentId = student.Id,
            StudentInvoiceId = invoiceId,
            Amount = 300m,
            Method = PaymentMethod.BankTransfer,
            Status = PaymentStatus.Completed
        }, admin.Id);
        Assert.True(p2.Success);

        var afterP2 = await db.StudentInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
        Assert.Equal(500m, afterP2.AmountPaid);
        Assert.Equal(InvoiceStatus.Paid, afterP2.Status);

        // Refund second payment -> reverts to PartiallyPaid
        var refundRes = await opsService.UpdatePaymentStatusAsync(p2.EntityId!.Value, PaymentStatus.Refunded);
        Assert.True(refundRes.Success);

        var afterRefund = await db.StudentInvoices.AsNoTracking().FirstAsync(i => i.Id == invoiceId);
        Assert.Equal(200m, afterRefund.AmountPaid);
        Assert.Equal(InvoiceStatus.PartiallyPaid, afterRefund.Status);

        // Cleanup synthetic test records
        var payRows = await db.PaymentTransactions.Where(p => p.Id == p1.EntityId || p.Id == p2.EntityId).ToListAsync();
        db.PaymentTransactions.RemoveRange(payRows);
        var invRow = await db.StudentInvoices.FindAsync(invoiceId);
        if (invRow != null) db.StudentInvoices.Remove(invRow);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task PayrollLifecycle_PreventsDuplicatesAndTracksApprovalToPaid()
    {
        using var scope = _factory.Services.CreateScope();
        var opsService = scope.ServiceProvider.GetRequiredService<IAdminOperationsService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();
        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();

        const int testYear = 2099;
        const int testMonth = 11;

        var existing = await db.PayrollRecords
            .Where(p => p.StaffUserId == teacher.Id && p.PeriodYear == testYear && p.PeriodMonth == testMonth)
            .ToListAsync();
        if (existing.Any())
        {
            db.PayrollRecords.RemoveRange(existing);
            await db.SaveChangesAsync();
        }

        var createRes = await opsService.CreatePayrollRecordAsync(new CreatePayrollInputModel
        {
            StaffUserId = teacher.Id,
            PeriodYear = testYear,
            PeriodMonth = testMonth,
            BaseSalary = 1000m,
            TeachingAllowance = 200m,
            Deductions = 50m,
            Notes = "Test period"
        }, admin.Id);
        Assert.True(createRes.Success);
        var payrollId = createRes.EntityId!.Value;

        var dupRes = await opsService.CreatePayrollRecordAsync(new CreatePayrollInputModel
        {
            StaffUserId = teacher.Id,
            PeriodYear = testYear,
            PeriodMonth = testMonth,
            BaseSalary = 1000m
        }, admin.Id);
        Assert.False(dupRes.Success);

        var approveRes = await opsService.UpdatePayrollStatusAsync(payrollId, PayrollStatus.Approved, null, admin.Id);
        Assert.True(approveRes.Success);

        var payRes = await opsService.UpdatePayrollStatusAsync(payrollId, PayrollStatus.Paid, "PAY-2099-01", admin.Id);
        Assert.True(payRes.Success);

        var vm = await opsService.GetPayrollPagedAsync(periodYear: testYear, periodMonth: testMonth);
        var entry = Assert.Single(vm.Items, i => i.Id == payrollId);
        Assert.Equal(1150m, entry.NetPay);
        Assert.Equal(PayrollStatus.Paid, entry.Status);
        Assert.NotNull(entry.PaidAtUtc);

        var row = await db.PayrollRecords.FindAsync(payrollId);
        if (row != null)
        {
            db.PayrollRecords.Remove(row);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task SearchStudents_SearchesByStudentIdNameEmailAndReturnsOpenInvoices()
    {
        using var scope = _factory.Services.CreateScope();
        var opsService = scope.ServiceProvider.GetRequiredService<IAdminOperationsService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();
        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();
        var student = (await userManager.GetUsersInRoleAsync("Student")).First();
        var semester = await db.Semesters.FirstAsync();

        var invoiceRes = await opsService.CreateInvoiceAsync(new CreateInvoiceInputModel
        {
            StudentId = student.Id,
            SemesterId = semester.Id,
            Description = "Search Student Invoice Test",
            AmountDue = 350m,
            DueDate = DateTime.UtcNow.Date.AddDays(15)
        }, admin.Id);
        Assert.True(invoiceRes.Success);
        var invoiceId = invoiceRes.EntityId!.Value;

        try
        {
            // Search by name
            var byName = await opsService.SearchStudentsForPaymentAsync(term: student.FullName);
            var matchedByName = Assert.Single(byName, s => s.Id == student.Id);
            Assert.Contains(matchedByName.OpenInvoices, inv => inv.Id == invoiceId && inv.BalanceRemaining == 350m);

            // Search by UniversityId (when populated) or Email
            string idOrEmailTerm = !string.IsNullOrWhiteSpace(student.UniversityId) ? student.UniversityId! : student.Email!;
            var byIdentifier = await opsService.SearchStudentsForPaymentAsync(term: idOrEmailTerm);
            Assert.Contains(byIdentifier, s => s.Id == student.Id);

            // Authorization & JSON endpoint verification
            using var anonymousClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false
            });
            var anonResp = await anonymousClient.GetAsync($"/Admin/SearchStudents?term={Uri.EscapeDataString(student.FullName)}");
            Assert.Equal(HttpStatusCode.Redirect, anonResp.StatusCode);

            using var authFactory = CreateTestAuthFactory();
            using var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher");
            using var studentClient = CreateRoleClient(authFactory, student, "Student");
            using var adminClient = CreateRoleClient(authFactory, admin, "Admin");

            Assert.Equal(HttpStatusCode.Forbidden, (await teacherClient.GetAsync("/Admin/SearchStudents")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await studentClient.GetAsync("/Admin/SearchStudents")).StatusCode);

            var adminJsonResp = await adminClient.GetAsync($"/Admin/SearchStudents?term={Uri.EscapeDataString(idOrEmailTerm)}");
            Assert.Equal(HttpStatusCode.OK, adminJsonResp.StatusCode);
            var jsonResults = await adminJsonResp.Content.ReadFromJsonAsync<List<StudentSearchResultViewModel>>();
            Assert.NotNull(jsonResults);
            Assert.Contains(jsonResults!, s => s.Id == student.Id && s.OpenInvoices.Any(i => i.Id == invoiceId));

            // Verify Payments view contains student search input
            var paymentsHtml = await (await adminClient.GetAsync("/Admin/Payments")).Content.ReadAsStringAsync();
            Assert.Contains("payStudentSearch", paymentsHtml, StringComparison.Ordinal);
        }
        finally
        {
            var invRow = await db.StudentInvoices.FindAsync(invoiceId);
            if (invRow != null)
            {
                db.StudentInvoices.Remove(invRow);
                await db.SaveChangesAsync();
            }
        }
    }
}
