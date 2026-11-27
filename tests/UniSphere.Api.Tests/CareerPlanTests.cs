using System.Net;
using System.Net.Http.Json;
using UniSphere.Api.Controllers;
using UniSphere.Api.Dtos;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

public class CareerPlanTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public CareerPlanTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public void CourseSkills_ReadsSkillsFromCourseSubjects()
    {
        Assert.Contains("SQL", CareerCatalog.CourseSkills("Database Systems", null));
        Assert.Contains("NLP", CareerCatalog.CourseSkills("Natural Language Processing", ""));
        Assert.Contains("Machine Learning", CareerCatalog.CourseSkills("Machine Learning", null));
        Assert.Empty(CareerCatalog.CourseSkills("Arabic Literature", null));
    }

    [Fact]
    public void MatchPercent_CountsPassedFullAndCurrentHalf()
    {
        var required = new[] { "Python", "SQL", "Git", "Docker" };
        var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "python", "SQL" };
        var learning = new HashSet<string> { "Git" };
        Assert.Equal(63, CareerCatalog.MatchPercent(required, have, learning));
        Assert.Equal(0, CareerCatalog.MatchPercent(Array.Empty<string>(), have, learning));
    }

    [Fact]
    public async Task Plan_RanksPathsAndSplitsCoursesByStatus()
    {
        var plan = await _factory.StudentClient.GetFromJsonAsync<StudentCareerPlanDto>("/api/career/plan");

        Assert.NotNull(plan);
        Assert.Equal(CareerController.PathCount, plan!.Paths.Count);
        Assert.Equal(plan.Paths.OrderByDescending(p => p.MatchPercent).Select(p => p.MatchPercent), plan.Paths.Select(p => p.MatchPercent));
        Assert.All(plan.Paths, p => Assert.All(p.NextCourses, c => Assert.NotEqual("Passed", c.Status)));
        Assert.All(plan.Courses, c => Assert.Contains(c.Status, new[] { "Passed", "In progress", "Not taken" }));
        Assert.Equal(plan.Courses.Count, plan.Courses.Select(c => c.CourseId).Distinct().Count());
        Assert.Empty(plan.SkillsHave.Intersect(plan.SkillsLearning, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Plan_IsForStudentsOnly()
    {
        var resp = await _factory.DoctorClient.GetAsync("/api/career/plan");
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
    }
}
