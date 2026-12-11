using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

public class SubjectTopicsTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public SubjectTopicsTests(ApiFactory factory) => _factory = factory;

    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 15)]
    [InlineData(3, 20)]
    public void TopicsForLevel_GrowsByFive(int level, int topics) =>
        Assert.Equal(topics, LevelRules.TopicsForLevel(level));

    [Fact]
    public void Compute_TracksProgressExamAndSmallSubjects()
    {
        Assert.Equal(new LevelState(0, 0, 0, 10, false, false), LevelRules.Compute(0, 0, 30));
        Assert.True(LevelRules.Compute(10, 0, 30).ExamReady);
        // Passed level 1 (10 topics), 2 more mastered toward level 2 which needs 15.
        Assert.Equal(new LevelState(1, 12, 2, 15, false, false), LevelRules.Compute(12, 1, 30));
        // A 6-topic subject: level 1 only needs the 6 topics it has.
        Assert.Equal(6, LevelRules.Compute(3, 0, 6).Needed);
        Assert.True(LevelRules.Compute(6, 1, 6).Completed);
        // Not split yet: size unknown, the first level still needs 10.
        Assert.Equal(10, LevelRules.Compute(0, 0, -1).Needed);
    }

    [Fact]
    public void SplitByParagraphs_GroupsShortParagraphsAndTitlesThem()
    {
        var text = "Learning objectives: know the layers.\n\n" + new string('a', 400) +
                   "\n\nWorked example: " + new string('b', 400) + "\n\nShort tail.";
        var topics = TopicService.SplitByParagraphs(text);
        Assert.Equal(2, topics.Count);
        Assert.Equal("Learning objectives", topics[0].Title);
        Assert.EndsWith("Short tail.", topics[1].Content);   // a tiny last paragraph joins the previous topic
    }

    [Fact]
    public async Task SubjectMap_SplitsLecturesOnce_AndOnlyTheNextTopicIsOpen()
    {
        var (client, courseId, otherCourseId) = await NewStudentWithCourseAsync();

        var map = await client.GetFromJsonAsync<SubjectMapDto>($"/api/student/subjects/{courseId}");
        Assert.NotNull(map);
        var topics = map!.Lectures.SelectMany(l => l.Topics).ToList();
        Assert.True(topics.Count >= 2);
        Assert.Equal("next", topics[0].State);
        Assert.All(topics.Skip(1), t => Assert.Equal("locked", t.State));
        Assert.Equal(new LevelStateDto(0, 0, 0, topics.Count, false, false), map.Level);

        // Opening the map again does not split the lectures a second time.
        var again = await client.GetFromJsonAsync<SubjectMapDto>($"/api/student/subjects/{courseId}");
        Assert.Equal(topics.Count, again!.Lectures.Sum(l => l.Topics.Count));

        var subjects = await client.GetFromJsonAsync<List<SubjectSummaryDto>>("/api/student/subjects");
        Assert.Contains(subjects!, s => s.CourseId == courseId);

        var topic = await client.GetFromJsonAsync<TopicDto>($"/api/student/topics/{topics[0].Id}");
        Assert.False(string.IsNullOrWhiteSpace(topic!.Content));

        // A subject the student does not take is not visible.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/student/subjects/{otherCourseId}")).StatusCode);
    }

    private async Task<(HttpClient Client, int CourseId, int OtherCourseId)> NewStudentWithCourseAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var course = new Course { Code = $"TOP{Random.Shared.Next(100, 999)}", Title = "Topics course" };
        var other = new Course { Code = $"OTH{Random.Shared.Next(100, 999)}", Title = "Other course" };
        db.Courses.AddRange(course, other);
        await db.SaveChangesAsync();
        var paragraph = string.Join(' ', Enumerable.Repeat("Layered networks wrap each message with headers.", 9));
        db.CourseMaterials.AddRange(
            new CourseMaterial { CourseId = course.Id, Type = "Lecture", Title = "Lecture 1: Layers",
                Content = $"Layers: {paragraph}\n\nHeaders: {paragraph}" },
            new CourseMaterial { CourseId = course.Id, Type = "Lecture", Title = "Lecture 2: Routing",
                Content = $"Routing: {paragraph}\n\nTables: {paragraph}" });
        var email = $"topics.{Guid.NewGuid():N}@unisphere.edu";
        var user = new User
        {
            FirstName = "Topic", LastName = "Student", FullName = "Topic Student", Email = email,
            PhoneNumber = "0100000000", Address = "Cairo", Gender = "Female", Age = 20,
            Major = "Computer Science", Department = "Computer Science",
            Role = UserRole.Student, PasswordHash = PasswordService.Hash("Student123!"),
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        db.Enrollments.Add(new Enrollment { UserId = user.Id, CourseId = course.Id, Semester = "Current", AttendancePercent = 100 });
        await db.SaveChangesAsync();
        return (_factory.AuthedClient(await _factory.LoginAsync(email, "Student123!")), course.Id, other.Id);
    }
}
