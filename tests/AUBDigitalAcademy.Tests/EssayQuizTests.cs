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
public sealed class EssayQuizTests
{
    private readonly TestWebApplicationFactory _factory;

    public EssayQuizTests(TestWebApplicationFactory factory)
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
    public async Task EssayQuiz_EndToEndAuthoringAutoSaveExpiryAndManualGrading_WorksCorrectly()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var context = sp.GetRequiredService<ApplicationDbContext>();
        var userManager = sp.GetRequiredService<UserManager<User>>();
        var quizService = sp.GetRequiredService<IQuizService>();
        var authoringService = sp.GetRequiredService<ICurriculumAuthoringService>();
        var gradebookService = sp.GetRequiredService<IGradebookService>();
        var teacherService = sp.GetRequiredService<ITeacherService>();

        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();
        var student = (await userManager.GetUsersInRoleAsync("Student")).First();
        var admin = (await userManager.GetUsersInRoleAsync("Admin")).First();

        var course = await context.Courses
            .AsNoTracking()
            .FirstAsync(c => c.TeacherId == teacher.Id);

        if (!await context.Enrollments.AnyAsync(e => e.CourseId == course.Id && e.StudentId == student.Id))
        {
            context.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = student.Id, EnrolledAt = DateTime.UtcNow });
            await context.SaveChangesAsync();
        }

        var chapterRes = await authoringService.CreateChapterAsync(course.Id, $"Essay Test Module {Guid.NewGuid():N}");
        Assert.True(chapterRes.IsSuccess);
        int chapterId = chapterRes.EntityId!.Value;

        var createQuizRes = await quizService.CreateQuizAsync(new QuizCreateViewModel
        {
            CourseId = course.Id,
            ChapterId = chapterId,
            Title = "Essay Evaluation Quiz",
            TimeLimitMinutes = 30,
            PassingScore = 60.0,
            MaxAttempts = 2,
            IsPublished = true
        });
        Assert.True(createQuizRes.IsSuccess);
        int courseItemId = createQuizRes.EntityId!.Value;
        var quiz = await context.Quizzes.AsNoTracking().FirstAsync(q => q.CourseItemId == courseItemId);

        // 1. Add MCQ question (4 pts) + Essay question (6 pts)
        var mcqAddRes = await quizService.AddQuestionAsync(quiz.Id, new QuestionViewModel
        {
            QuizId = quiz.Id,
            Text = "Which HTTP method creates a resource?",
            Type = QuestionType.MultipleChoice,
            Points = 4.0,
            Order = 1,
            Options = new List<QuestionOptionViewModel>
            {
                new() { Text = "POST", IsCorrect = true },
                new() { Text = "GET", IsCorrect = false }
            }
        });
        Assert.True(mcqAddRes.IsSuccess);
        int mcqId = mcqAddRes.EntityId!.Value;
        var mcqCorrectOptionId = await context.QuestionOptions
            .Where(o => o.QuestionId == mcqId && o.IsCorrect)
            .Select(o => o.Id)
            .FirstAsync();

        var essayAddRes = await quizService.AddQuestionAsync(quiz.Id, new QuestionViewModel
        {
            QuizId = quiz.Id,
            Text = "Explain the benefits of repository/service separation.",
            Type = QuestionType.Essay,
            Points = 6.0,
            Order = 2,
            Options = new List<QuestionOptionViewModel>() // Must succeed with 0 options
        });
        Assert.True(essayAddRes.IsSuccess);
        int essayId = essayAddRes.EntityId!.Value;

        // Verify UpdateQuestionAsync also supports Essay edits without options
        var essayUpdateRes = await quizService.UpdateQuestionAsync(new QuestionViewModel
        {
            Id = essayId,
            QuizId = quiz.Id,
            Text = "Explain how dependency injection and service separation improve testability.",
            Type = QuestionType.Essay,
            Points = 6.0,
            Order = 2
        });
        Assert.True(essayUpdateRes.IsSuccess);

        // 2. Open Student Quiz Player -> creates active attempt, test essay draft auto-save
        var player = await quizService.GetStudentQuizPlayerAsync(course.Id, courseItemId, student.Id);
        Assert.NotNull(player);
        Assert.True(player!.ActiveAttemptId.HasValue);
        int attemptId = player.ActiveAttemptId.Value;

        var saveEssayRes = await quizService.SaveQuizEssayAnswerAsync(
            student.Id,
            course.Id,
            courseItemId,
            attemptId,
            essayId,
            "  Draft essay response preserved across refreshes.  ");
        Assert.True(saveEssayRes.IsSuccess);

        var reloadedPlayer = await quizService.GetStudentQuizPlayerAsync(course.Id, courseItemId, student.Id);
        Assert.NotNull(reloadedPlayer);
        Assert.Equal("Draft essay response preserved across refreshes.", reloadedPlayer!.SavedEssayAnswers[essayId]);

        // 3. Submit Quiz (MCQ correct = 4/10 = 40%, Essay response submitted -> Pending Manual Grading)
        var (submitRes, outcome) = await quizService.SubmitQuizAsync(
            student.Id,
            course.Id,
            courseItemId,
            new Dictionary<int, int> { [mcqId] = mcqCorrectOptionId },
            attemptId,
            requireActiveAttempt: true,
            essayAnswers: new Dictionary<int, string>
            {
                [essayId] = "Service decomposition isolates business logic and improves unit testability."
            });

        Assert.True(submitRes.IsSuccess);
        Assert.NotNull(outcome);
        Assert.True(outcome!.RequiresManualGrading);
        Assert.False(outcome.IsManualGradingCompleted);
        Assert.True(outcome.IsPendingManualGrading);
        Assert.False(outcome.IsPassed);
        Assert.Equal(40.0, outcome.Score);

        // Result page & student gradebook reflect Pending Review
        var resultView = await quizService.GetStudentQuizResultAsync(course.Id, courseItemId, outcome.SubmissionId, student.Id);
        Assert.NotNull(resultView);
        Assert.True(resultView!.IsPendingManualGrading);
        var essayResultQ = resultView.Questions.Single(q => q.QuestionId == essayId);
        Assert.Equal(QuestionType.Essay, essayResultQ.Type);
        Assert.True(essayResultQ.IsPendingManualGrade);
        Assert.Equal("Service decomposition isolates business logic and improves unit testability.", essayResultQ.StudentAnswerText);

        var gradesBefore = await gradebookService.GetStudentGradesAsync(student.Id, course.Id);
        var quizGradeBefore = gradesBefore.GradeItems.First(g => g.CourseItemId == courseItemId && g.AssessmentType == "Quiz");
        Assert.Equal("Pending Review", quizGradeBefore.StatusDisplay);
        Assert.False(quizGradeBefore.IsPassed);

        // 4. Reject unauthorized grader (another teacher or student) and invalid score bounds
        var unauthorizedGrade = await teacherService.GradeQuizSubmissionAsync(
            outcome.SubmissionId,
            new Dictionary<int, double> { [essayId] = 5.0 },
            null,
            student.Id);
        Assert.False(unauthorizedGrade.Success);

        var outOfRangeGrade = await teacherService.GradeQuizSubmissionAsync(
            outcome.SubmissionId,
            new Dictionary<int, double> { [essayId] = 99.0 },
            null,
            teacher.Id);
        Assert.False(outOfRangeGrade.Success);

        // 5. Authorized teacher grades Essay (5.0 / 6.0 -> total 9.0 / 10.0 = 90.0%, >= 60% passing mark)
        var gradeRes = await teacherService.GradeQuizSubmissionAsync(
            outcome.SubmissionId,
            new Dictionary<int, double> { [essayId] = 5.0 },
            new Dictionary<int, string?> { [essayId] = "Clear explanation with concrete architectural points." },
            teacher.Id);
        Assert.True(gradeRes.Success);

        var gradedResult = await quizService.GetStudentQuizResultAsync(course.Id, courseItemId, outcome.SubmissionId, student.Id);
        Assert.NotNull(gradedResult);
        Assert.False(gradedResult!.IsPendingManualGrading);
        Assert.True(gradedResult.IsManualGradingCompleted);
        Assert.True(gradedResult.IsPassed);
        Assert.Equal(90.0, gradedResult.Score);
        Assert.Equal(9.0, gradedResult.EarnedPoints);
        var gradedEssayQ = gradedResult.Questions.Single(q => q.QuestionId == essayId);
        Assert.False(gradedEssayQ.IsPendingManualGrade);
        Assert.Equal(5.0, gradedEssayQ.EarnedPoints);
        Assert.Equal("Clear explanation with concrete architectural points.", gradedEssayQ.GraderFeedback);

        var gradesAfter = await gradebookService.GetStudentGradesAsync(student.Id, course.Id);
        var quizGradeAfter = gradesAfter.GradeItems.First(g => g.CourseItemId == courseItemId && g.AssessmentType == "Quiz");
        Assert.Equal("Passed", quizGradeAfter.StatusDisplay);
        Assert.True(quizGradeAfter.IsPassed);
        Assert.Equal(90.0, quizGradeAfter.Score);

        // 6. Attempt #2: Timer expires after essay draft auto-save -> finalizes pre-deadline essay draft text!
        var (start2Res, attempt2) = await quizService.StartNextQuizAttemptAsync(student.Id, course.Id, courseItemId);
        Assert.True(start2Res.IsSuccess);
        Assert.NotNull(attempt2);

        var saveDraft2 = await quizService.SaveQuizEssayAnswerAsync(
            student.Id,
            course.Id,
            courseItemId,
            attempt2!.Id,
            essayId,
            "Saved before deadline expiration.");
        Assert.True(saveDraft2.IsSuccess);

        // Force deadline past grace window directly in DB to simulate timer expiration
        await context.QuizAttempts
            .Where(qa => qa.Id == attempt2.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(qa => qa.DeadlineUtc, DateTime.UtcNow.AddMinutes(-5)));

        var playerAfterExpiry = await quizService.GetStudentQuizPlayerAsync(course.Id, courseItemId, student.Id);
        Assert.NotNull(playerAfterExpiry);
        Assert.NotNull(playerAfterExpiry!.ExpiredAttemptNotice);
        var expiredSub = await context.QuizSubmissions
            .AsNoTracking()
            .Include(s => s.Answers)
            .Where(s => s.QuizId == quiz.Id && s.StudentId == student.Id && s.IsAutoFinalized)
            .OrderByDescending(s => s.Id)
            .FirstOrDefaultAsync();
        Assert.NotNull(expiredSub);
        Assert.Equal("Saved before deadline expiration.", expiredSub!.Answers.Single(a => a.QuestionId == essayId).AnswerText);
        Assert.NotNull(admin); // Keep admin referenced cleanly
    }

    [Fact]
    public async Task HttpWorkflow_EssayQuestionAuthoringAndTeacherGrading_SucceedsEndToEnd()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var context = sp.GetRequiredService<ApplicationDbContext>();
        var userManager = sp.GetRequiredService<UserManager<User>>();
        var quizService = sp.GetRequiredService<IQuizService>();
        var authoringService = sp.GetRequiredService<ICurriculumAuthoringService>();

        var teacher = (await userManager.GetUsersInRoleAsync("Teacher")).First();
        var student = (await userManager.GetUsersInRoleAsync("Student")).First();
        var course = await context.Courses.AsNoTracking().FirstAsync(c => c.TeacherId == teacher.Id);

        if (!await context.Enrollments.AnyAsync(e => e.CourseId == course.Id && e.StudentId == student.Id))
        {
            context.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = student.Id, EnrolledAt = DateTime.UtcNow });
            await context.SaveChangesAsync();
        }

        var chapterRes = await authoringService.CreateChapterAsync(course.Id, $"HTTP Essay Module {Guid.NewGuid():N}");
        Assert.True(chapterRes.IsSuccess);

        var quizRes = await quizService.CreateQuizAsync(new QuizCreateViewModel
        {
            CourseId = course.Id,
            ChapterId = chapterRes.EntityId!.Value,
            Title = "HTTP Essay Quiz",
            TimeLimitMinutes = 20,
            PassingScore = 50.0,
            MaxAttempts = 1,
            IsPublished = true
        });
        Assert.True(quizRes.IsSuccess);
        int courseItemId = quizRes.EntityId!.Value;
        var quiz = await context.Quizzes.AsNoTracking().FirstAsync(q => q.CourseItemId == courseItemId);

        using var authFactory = CreateTestAuthFactory();
        using var teacherClient = CreateRoleClient(authFactory, teacher, "Teacher");
        using var studentClient = CreateRoleClient(authFactory, student, "Student");

        // Teacher posts AddQuestion with Type=Essay (no options sent)
        var addQuestionToken = await FetchAntiforgeryTokenAsync(teacherClient, $"/Academic/QuizQuestions/{quiz.Id}");
        var addQuestionResp = await teacherClient.PostAsync("/Academic/AddQuestion", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = addQuestionToken,
            ["QuizId"] = quiz.Id.ToString(),
            ["Type"] = "Essay",
            ["Text"] = "Describe SOLID principles in C#.",
            ["Points"] = "10",
            ["Order"] = "1"
        }));
        Assert.Equal(HttpStatusCode.Redirect, addQuestionResp.StatusCode);

        var essayQuestion = await context.Questions
            .AsNoTracking()
            .FirstOrDefaultAsync(q => q.QuizId == quiz.Id && q.Type == QuestionType.Essay);
        Assert.NotNull(essayQuestion);

        // Student opens quiz -> textarea rendered, auto-saves draft answer, and submits via HTTP
        var quizUrl = $"/Student/Course/{course.Id}/Quiz/{courseItemId}";
        var quizPageResp = await studentClient.GetAsync(quizUrl);
        Assert.Equal(HttpStatusCode.OK, quizPageResp.StatusCode);
        var quizHtml = await quizPageResp.Content.ReadAsStringAsync();
        Assert.Contains("quiz-essay-textarea", quizHtml, StringComparison.Ordinal);

        var studentToken = Regex.Match(quizHtml, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase).Groups[1].Value;
        var attemptIdMatch = Regex.Match(quizHtml, @"name=""attemptId""[^>]*value=""(\d+)""", RegexOptions.IgnoreCase);
        Assert.True(attemptIdMatch.Success);
        string attemptId = attemptIdMatch.Groups[1].Value;

        var saveResp = await studentClient.PostAsync($"/Student/Course/{course.Id}/Quiz/{courseItemId}/SaveAnswer", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = studentToken,
            ["attemptId"] = attemptId,
            ["questionId"] = essayQuestion!.Id.ToString(),
            ["answerText"] = "HTTP draft response"
        }));
        Assert.Equal(HttpStatusCode.OK, saveResp.StatusCode);

        var submitResp = await studentClient.PostAsync($"/Student/Course/{course.Id}/Quiz/{courseItemId}/Submit", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = studentToken,
            ["courseId"] = course.Id.ToString(),
            ["courseItemId"] = courseItemId.ToString(),
            ["attemptId"] = attemptId,
            [$"essayAnswers[{essayQuestion.Id}]"] = "Single responsibility keeps classes cohesive."
        }));
        Assert.Equal(HttpStatusCode.Redirect, submitResp.StatusCode);

        var submission = await context.QuizSubmissions
            .AsNoTracking()
            .FirstAsync(s => s.QuizId == quiz.Id && s.StudentId == student.Id);

        // Student is forbidden from grading submissions
        var gradePageResp = await teacherClient.GetAsync($"/Teacher/QuizSubmissions?quizId={quiz.Id}");
        Assert.Equal(HttpStatusCode.OK, gradePageResp.StatusCode);
        var gradePageHtml = await gradePageResp.Content.ReadAsStringAsync();
        Assert.Contains("Single responsibility keeps classes cohesive.", gradePageHtml, StringComparison.Ordinal);

        var teacherToken = Regex.Match(gradePageHtml, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase).Groups[1].Value;

        var studentForbiddenGrade = await studentClient.PostAsync("/Teacher/GradeQuizSubmission", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = studentToken,
            ["submissionId"] = submission.Id.ToString(),
            ["quizId"] = quiz.Id.ToString(),
            [$"questionScores[{essayQuestion.Id}]"] = "10"
        }));
        Assert.Equal(HttpStatusCode.Forbidden, studentForbiddenGrade.StatusCode);

        // Authorized Teacher grades essay submission via HTTP POST
        var teacherGradeResp = await teacherClient.PostAsync("/Teacher/GradeQuizSubmission", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = teacherToken,
            ["submissionId"] = submission.Id.ToString(),
            ["quizId"] = quiz.Id.ToString(),
            [$"questionScores[{essayQuestion.Id}]"] = "8",
            [$"questionFeedback[{essayQuestion.Id}]"] = "Strong answer!"
        }));
        Assert.Equal(HttpStatusCode.Redirect, teacherGradeResp.StatusCode);

        var gradedSub = await context.QuizSubmissions
            .AsNoTracking()
            .FirstAsync(s => s.Id == submission.Id);
        Assert.True(gradedSub.IsManualGradingCompleted);
        Assert.True(gradedSub.IsPassed);
        Assert.Equal(80.0, gradedSub.Score);
    }
}
