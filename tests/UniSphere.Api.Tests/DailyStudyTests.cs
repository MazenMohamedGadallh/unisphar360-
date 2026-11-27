using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

public class DailyStudyTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public DailyStudyTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Today_PlanPointsAtLessons_AndMistakesComeBackAsReviews()
    {
        var student = _factory.StudentClient;

        var plan = await student.GetFromJsonAsync<TodayPlanDto>("/api/student/today");
        Assert.NotNull(plan);
        Assert.NotEmpty(plan!.Subjects!);
        Assert.All(plan.Subjects!, s => Assert.True(s.CourseId > 0 && s.Minutes >= DifficultyRules.MinMinutesPerSubject && s.TopicsTarget >= 1));
        // The hardest subject for this student comes first.
        Assert.Equal(plan.Subjects!.Max(s => s.Difficulty), plan.Subjects![0].Difficulty);

        // The same student on the same day always gets the same plan.
        var again = await student.GetFromJsonAsync<TodayPlanDto>("/api/student/today");
        Assert.Equal(plan.Subjects!.Select(s => (s.CourseId, s.Minutes)), again!.Subjects!.Select(s => (s.CourseId, s.Minutes)));

        var materialId = plan.Subjects!.First(s => s.MaterialId != null).MaterialId!.Value;
        var first = await student.PostAsJsonAsync("/api/student/today/mistakes", new RecordMistakesRequest(new[] { materialId }));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        // A second mistake on the same topic before the review does not stack another review.
        await student.PostAsJsonAsync("/api/student/today/mistakes", new RecordMistakesRequest(new[] { materialId }));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var reviews = await db.StudyPlanItems.AsNoTracking()
            .Where(i => i.MaterialId == materialId && i.Note == DailyStudyService.ReviewNote)
            .ToListAsync();
        var review = Assert.Single(reviews);
        Assert.Equal(DateTime.Today.AddDays(1), review.Date);
        Assert.Equal(1, review.ReviewLevel);

        // Materials from courses the student does not take are ignored.
        var mazenId = await db.Users.Where(u => u.Email == "mazenmohamed@unisphere.edu").Select(u => u.Id).SingleAsync();
        var foreign = await db.CourseMaterials.AsNoTracking()
            .Where(m => !db.Enrollments.Any(e => e.CourseId == m.CourseId && e.UserId == mazenId))
            .Select(m => m.Id).FirstAsync();
        var resp = await student.PostAsJsonAsync("/api/student/today/mistakes", new RecordMistakesRequest(new[] { foreign }));
        var body = await resp.Content.ReadFromJsonAsync<Dictionary<string, int>>();
        Assert.Equal(0, body!["reviewsAdded"]);
    }

    [Fact]
    public async Task History_ShowsEachMasteredTopicWithItsTime_NewestFirst()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mazenId = await db.Users.Where(u => u.Email == "mazenmohamed@unisphere.edu").Select(u => u.Id).SingleAsync();
        var course = await db.Courses.FirstAsync();
        var material = await db.CourseMaterials.FirstAsync(m => m.CourseId == course.Id);
        var older = new Models.CourseTopic { CourseId = course.Id, MaterialId = material.Id, OrderIndex = 9001, Title = "History test A" };
        var newer = new Models.CourseTopic { CourseId = course.Id, MaterialId = material.Id, OrderIndex = 9002, Title = "History test B" };
        db.CourseTopics.AddRange(older, newer);
        await db.SaveChangesAsync();
        var at = DateTime.UtcNow.AddMinutes(-5);
        db.TopicProgress.AddRange(
            new Models.TopicProgress { UserId = mazenId, TopicId = older.Id, MasteredAtUtc = at.AddDays(-1) },
            new Models.TopicProgress { UserId = mazenId, TopicId = newer.Id, MasteredAtUtc = at });
        await db.SaveChangesAsync();

        var history = await _factory.StudentClient.GetFromJsonAsync<List<ProgressEventDto>>("/api/student/today/history");

        var mine = history!.Where(e => e.Title.StartsWith("History test")).ToList();
        Assert.Equal(new[] { "History test B", "History test A" }, mine.Select(e => e.Title));
        Assert.All(mine, e => Assert.True(e.IsTopic && e.CourseTitle == course.Title && e.TopicId != null));
        Assert.Equal(at.ToLocalTime(), mine[0].At, TimeSpan.FromSeconds(1));
        Assert.Equal(history.OrderByDescending(e => e.At).Select(e => e.At), history.Select(e => e.At));
    }

    [Fact]
    public async Task Today_IsForStudentsOnly()
    {
        var resp = await _factory.DoctorClient.GetAsync("/api/student/today");
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
    }

    [Fact]
    public void Streak_CountsDaysInARow_AndTodayIsStillOpen()
    {
        var today = new DateTime(2026, 11, 20);
        // Studied yesterday and the 2 days before, gap, then older days: today not done yet.
        var dates = new[] { today.AddDays(-1), today.AddDays(-2), today.AddDays(-3), today.AddDays(-5) };
        Assert.Equal(3, DailyStudyService.Streak(dates, today));
        Assert.Equal(4, DailyStudyService.Streak(dates.Append(today.AddHours(9)), today));
        Assert.Equal(0, DailyStudyService.Streak(new[] { today.AddDays(-2) }, today));
    }

    [Fact]
    public void BestExcerpt_PicksTheParagraphAboutTheQuestion()
    {
        var content = "Intro to the course.\n\nA binary search tree keeps smaller keys on the left subtree.\n\nHashing maps keys to buckets.";
        var excerpt = DailyStudyService.BestExcerpt(content, "Where does a binary search tree keep smaller keys?");
        Assert.StartsWith("A binary search tree", excerpt);
    }
}
