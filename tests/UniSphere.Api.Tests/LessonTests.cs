using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

public class LessonTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public LessonTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public void StyleOf_IsStableAndInstructionsFollowTheTags()
    {
        Assert.Equal("default", LessonService.StyleOf(Array.Empty<string>()));
        Assert.Equal("memorization+focus", LessonService.StyleOf(new[] { "focus", "memorization" }));
        var text = LessonService.StyleInstructions("memorization+focus");
        Assert.Contains("memory aid", text);
        Assert.Contains("short parts", text);
        Assert.DoesNotContain("step by step", LessonService.StyleInstructions("default"));
    }

    [Fact]
    public void ParseItem_TrueFalseBecomesTwoChoices_AndWrittenNeedsAModelAnswer()
    {
        var tf = LessonService.ParseItem(Parse("""{"type":"TrueFalse","question":"Q","answer":"False"}"""), 7)!;
        Assert.Equal(new[] { "True", "False" }, tf.Options);
        Assert.Equal(1, tf.CorrectIndex);
        Assert.Null(LessonService.ParseItem(Parse("""{"type":"Essay","question":"Why?"}"""), 7));
        var mcq = LessonService.ParseItem(Parse("""{"type":"MCQ","question":"Q","options":["a","b","c"],"correctIndex":2}"""), 7)!;
        Assert.Equal(2, mcq.CorrectIndex);
    }

    [Fact]
    public void CoversAll_TheLevelExamNeedsAQuestionOnEveryTopic()
    {
        var topics = new[] { new CourseTopic { Id = 1 }, new CourseTopic { Id = 2 }, new CourseTopic { Id = 3 } };
        QuizItem Q(int topic) => new("MCQ", "Q", new[] { "a", "b" }, 0, "", "", topic);
        Assert.True(LessonService.CoversAll(new[] { Q(1), Q(2), Q(3) }, topics));
        Assert.False(LessonService.CoversAll(new[] { Q(1) }, topics));
        Assert.False(LessonService.CoversAll(new[] { Q(1), Q(1), Q(2) }, topics));
    }

    [Fact]
    public void KeywordVerdict_NeedsHalfTheKeyWords()
    {
        Assert.True(LessonService.KeywordVerdict("routers forward packets between networks", "Routers forward packets between different networks").Correct);
        Assert.False(LessonService.KeywordVerdict("no idea", "Routers forward packets between different networks").Correct);
    }

    [Fact]
    public async Task OnlyAPerfectScoreMastersTheTopic_AndMistakesGetExplainedAgain()
    {
        var (client, courseId) = await NewStudentAsync();
        var map = await client.GetFromJsonAsync<SubjectMapDto>($"/api/student/subjects/{courseId}");
        var topics = map!.Lectures.SelectMany(l => l.Topics).ToList();
        var first = topics[0].Id;

        // The lesson always has something to read and a video search, even without the AI.
        var lesson = await client.GetFromJsonAsync<TopicLessonDto>($"/api/student/topics/{first}/lesson");
        Assert.NotEmpty(lesson!.Parts);
        Assert.StartsWith("https://www.youtube.com/results?search_query=", lesson.YouTubeUrl);

        // A locked topic cannot be quizzed, and the level exam is not ready yet.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/student/topics/{topics[^1].Id}/quiz", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/student/subjects/{courseId}/level-exam", null)).StatusCode);

        var items = new[]
        {
            new QuizItem("MCQ", "Which layer routes?", new[] { "Link", "Network", "App", "Physical" }, 1, "", "The network layer routes.", first),
            new QuizItem("TrueFalse", "TCP is connectionless.", new[] { "True", "False" }, 1, "", "TCP is connection-oriented.", first),
            new QuizItem("Essay", "Why do routers exist?", Array.Empty<string>(), -1, "Routers forward packets between different networks", "", first),
        };

        var wrong = await SubmitAsync(client, await StoreQuizAsync(client, courseId, first, items),
            new QuizAnswerDto(0, 1, null), new QuizAnswerDto(1, 0, null), new QuizAnswerDto(2, null, "no idea"));
        Assert.False(wrong.Passed);
        Assert.Equal(1, wrong.Correct);
        Assert.False(string.IsNullOrWhiteSpace(wrong.ReExplanation));
        Assert.Equal(0, wrong.Level!.Points);

        var quizId = await StoreQuizAsync(client, courseId, first, items);
        var right = await SubmitAsync(client, quizId,
            new QuizAnswerDto(0, 1, null), new QuizAnswerDto(1, 1, null),
            new QuizAnswerDto(2, null, "routers forward packets between networks"));
        Assert.True(right.Passed);
        Assert.Equal(1, right.Level!.Points);
        Assert.Equal(topics[1].Id, right.NextTopicId);

        // A submitted quiz cannot be submitted again, and nobody else can submit it.
        var again = await client.PostAsJsonAsync($"/api/student/quizzes/{quizId}/submit", new SubmitQuizRequest(null));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var other = await _factory.StudentClient.PostAsJsonAsync($"/api/student/quizzes/{quizId}/submit", new SubmitQuizRequest(null));
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    private async Task<int> StoreQuizAsync(HttpClient client, int courseId, int topicId, QuizItem[] items)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = await db.Enrollments.Where(e => e.CourseId == courseId).Select(e => e.UserId).FirstAsync();
        var quiz = new StudentQuiz
        {
            UserId = userId, CourseId = courseId, TopicId = topicId, Total = items.Length,
            QuestionsJson = JsonSerializer.Serialize(items, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
        };
        db.StudentQuizzes.Add(quiz);
        await db.SaveChangesAsync();
        return quiz.Id;
    }

    private static async Task<QuizResultDto> SubmitAsync(HttpClient client, int quizId, params QuizAnswerDto[] answers)
    {
        var resp = await client.PostAsJsonAsync($"/api/student/quizzes/{quizId}/submit", new SubmitQuizRequest(answers));
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<QuizResultDto>())!;
    }

    private async Task<(HttpClient Client, int CourseId)> NewStudentAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var course = new Course { Code = $"LES{Random.Shared.Next(100, 999)}", Title = "Lesson course" };
        db.Courses.Add(course);
        await db.SaveChangesAsync();
        var paragraph = string.Join(' ', Enumerable.Repeat("Routers forward packets between different networks.", 9));
        db.CourseMaterials.Add(new CourseMaterial
        {
            CourseId = course.Id, Type = "Lecture", Title = "Lecture 1: Routing",
            Content = $"Routing: {paragraph}\n\nTables: {paragraph}\n\nPaths: {paragraph}",
        });
        var email = $"lesson.{Guid.NewGuid():N}@unisphere.edu";
        var user = new User
        {
            FirstName = "Lesson", LastName = "Student", FullName = "Lesson Student", Email = email,
            PhoneNumber = "0100000000", Address = "Cairo", Gender = "Male", Age = 20,
            Major = "Computer Science", Department = "Computer Science",
            Role = UserRole.Student, PasswordHash = PasswordService.Hash("Student123!"),
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        db.Enrollments.Add(new Enrollment { UserId = user.Id, CourseId = course.Id, Semester = "Current", AttendancePercent = 100 });
        await db.SaveChangesAsync();
        return (_factory.AuthedClient(await _factory.LoginAsync(email, "Student123!")), course.Id);
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;
}
