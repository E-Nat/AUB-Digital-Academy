using AUBDigitalAcademy.Data;
using AUBDigitalAcademy.Tests.Infrastructure;

namespace AUBDigitalAcademy.Tests;

[Collection(TestDatabaseCollection.Name)]
public sealed class LegacyRunnerTests
{
    private readonly TestWebApplicationFactory _factory;

    public LegacyRunnerTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    // --- Previously Wired Runners (25) ---

    [Fact]
    public Task AcademicLookup_Passes()
        => AcademicLookupTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task ApiAuth2Fa_Passes()
        => ApiAuth2FaIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task AssistanceRole_Passes()
        => AssistanceIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task AuthIntegration_Passes()
        => AuthIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task CourseAccessModePrerequisites_Passes()
        => CourseAccessModePrerequisitesTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task CourseIntegration_Passes()
        => CourseIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public async Task EnrollmentBackend_Passes()
    {
        var exitCode = await EnrollmentBackendTestRunner.RunTestsAsync(_factory.Services);
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public async Task EnrollmentUiIntegration_Passes()
    {
        var exitCode = await EnrollmentUiIntegrationTestRunner.RunTestsAsync(_factory.Services);
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public Task GoogleAccountLinkingSecurity_Passes()
        => GoogleAccountLinkingSecurityTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task GoogleOAuth2Fa_Passes()
        => GoogleOAuth2FaIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task LessonDiscussions_Passes()
        => LessonDiscussionsIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task NavigationPhase1_Passes()
        => NavigationPhase1TestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task NavigationPhase2_Passes()
        => NavigationPhase2TestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task NotificationAnnouncement_Passes()
        => NotificationAnnouncementIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task PasswordResetSecurity_Passes()
        => PasswordResetSecurityTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task QuizIntegration_Passes()
        => QuizIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task RegistrationTelegram_Passes()
        => RegistrationTelegramIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task RegistrationTelegramSecurity_Passes()
        => RegistrationTelegramSecurityTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task StoredXss_Passes()
        => StoredXssIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task StudentLearningAssessment_Passes()
        => StudentLearningAssessmentTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task StudentProgress_Passes()
        => StudentProgressIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task TeacherPortal_Passes()
        => TeacherPortalTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task TelegramLogRedaction_Passes()
        => TelegramLogRedactionTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task UserManagement_Passes()
        => UserManagementTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task VideoWatchTracking_Passes()
        => VideoWatchTrackingTestRunner.RunTestsAsync(_factory.Services);

    // --- Previously Unwired Runners (8) ---

    [Fact]
    public Task CourseCreation_Passes()
        => CourseCreationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task CourseDelete_Passes()
        => CourseDeleteTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task CurriculumEndToEnd_Passes()
        => CurriculumEndToEndIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task LessonCrud_Passes()
        => LessonCrudTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task ModuleCrud_Passes()
        => ModuleCrudTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task ModuleUiIntegration_Passes()
        => ModuleUiIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task StudentFlowIntegration_Passes()
        => StudentFlowIntegrationTestRunner.RunTestsAsync(_factory.Services);

    [Fact]
    public Task StudentPlayerIntegration_Passes()
        => StudentPlayerIntegrationTestRunner.RunTestsAsync(_factory.Services);
}
