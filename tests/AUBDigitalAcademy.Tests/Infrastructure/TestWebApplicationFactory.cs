using AUBDigitalAcademy.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace AUBDigitalAcademy.Tests.Infrastructure;

[CollectionDefinition(Name)]
public sealed class TestDatabaseCollection : ICollectionFixture<TestWebApplicationFactory>
{
    public const string Name = "TestDatabase";
}

public sealed class TestWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string DefaultLocalTestConnection =
        "Server=localhost,1433;Database=AUBDigitalAcademy_Test;User Id=sa;Password=YourStrongPasswordHere!;MultipleActiveResultSets=true;TrustServerCertificate=True";

    private sealed class TestingHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "AUBDigitalAcademy";
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    public string TestConnectionString { get; }

    public TestWebApplicationFactory()
    {
        var configured = Environment.GetEnvironmentVariable("TEST_DB_CONNECTION");
        if (string.IsNullOrWhiteSpace(configured))
        {
            configured = DefaultLocalTestConnection;
        }

        var guardResult = TestDatabaseGuard.EnsureSafeTestConnection(configured, new TestingHostEnvironment());
        if (!guardResult.IsValid)
        {
            throw new InvalidOperationException($"[TEST GUARD BLOCKED] {guardResult.DiagnosticMessage}");
        }

        TestConnectionString = configured;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", TestConnectionString);
        builder.UseSetting("ConnectionStrings:TestConnection", TestConnectionString);

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = TestConnectionString,
                ["ConnectionStrings:TestConnection"] = TestConnectionString,
                ["Jwt:Secret"] = "AUB_Test_Jwt_Secret_Key_At_Least_32_Bytes_Long_For_HS256_Tests_2026",
                ["Jwt:Issuer"] = "AUBDigitalAcademy",
                ["Jwt:Audience"] = "AUBDigitalAcademy.Api",
                ["Jwt:ExpirationMinutes"] = "60",
                ["Telegram:BotToken"] = "",
                ["Telegram:ChatId"] = "",
                ["Telegram:MessageThreadId"] = "",
                ["Authentication:Google:ClientId"] = "",
                ["Authentication:Google:ClientSecret"] = ""
            });
        });
    }

    public async Task InitializeAsync()
    {
        // Force server host creation and verify the app DbContext targets AUBDigitalAcademy_Test only.
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var conn = db.Database.GetDbConnection();
            var guard = TestDatabaseGuard.EnsureSafeTestConnection(
                conn.ConnectionString,
                new TestingHostEnvironment());
            if (!guard.IsValid)
            {
                throw new InvalidOperationException($"[TEST GUARD BLOCKED] ApplicationDbContext unsafe connection: {guard.DiagnosticMessage}");
            }
        }

        var initResult = await TestDatabaseInitializer.InitializeAsync(TestConnectionString, Services);
        if (!initResult.IsSuccess)
        {
            throw new InvalidOperationException($"[TEST INIT FAILED] {initResult.DiagnosticMessage}");
        }
    }

    public new Task DisposeAsync()
    {
        return base.DisposeAsync().AsTask();
    }
}
