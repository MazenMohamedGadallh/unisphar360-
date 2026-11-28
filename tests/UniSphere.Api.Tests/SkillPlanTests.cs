using System.Net;
using System.Net.Http.Json;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

public class SkillPlanTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public void Schedule_PacksItemsIntoWeeks_AndCarriesLongOnesOver()
    {
        var plan = SkillPlanService.Schedule([("A", 10), ("B", 4), ("C", 6)], hoursPerWeek: 6);
        Assert.Equal([("A", 10, 1, 2), ("B", 4, 2, 3), ("C", 6, 3, 4)], plan);
    }

    [Fact]
    public void Hours_LearningFromScratchTakesLongerThanProving()
    {
        static SkillStatus Row(string evidence, string priority) =>
            new("SQL", evidence, false, null, false, false, false, 0, priority, "", "");
        Assert.Equal(10, SkillPlanService.EstimateHours(Row("Not evidenced", "High")));
        Assert.Equal(8, SkillPlanService.EstimateHours(Row("Not evidenced", "Medium")));
        Assert.Equal(4, SkillPlanService.EstimateHours(Row("Mentioned in your CV", "Low")));
    }

    [Fact]
    public void Resources_EveryLabSkillHasAVideoAndAReadingLink()
    {
        foreach (var skill in SkillLabService.Skills)
        {
            var list = SkillResources.For(skill);
            Assert.Contains(list, r => r.Kind == "Video" && r.Url.StartsWith("https://www.youtube.com/results?search_query="));
            Assert.Contains(list, r => r.Kind != "Video");
            Assert.All(list, r => Assert.StartsWith("https://", r.Url));
        }
    }

    [Fact]
    public async Task Plan_IsBuiltInWeeks_WithResources_AndRebuildKeepsFinishedWork()
    {
        var client = CareerTestHelpers.NewGraduate(factory);
        var empty = await CareerTestHelpers.Json(client.GetAsync("/api/graduate/skill-plan"));
        Assert.Equal(0, empty.GetProperty("weeks").GetArrayLength());

        var plan = await CareerTestHelpers.Json(client.PostAsJsonAsync("/api/graduate/skill-plan", new { hoursPerWeek = 8, role = "Backend Developer" }));
        var weeks = plan.GetProperty("weeks").EnumerateArray().ToList();
        Assert.NotEmpty(weeks);
        var items = weeks.SelectMany(w => w.GetProperty("items").EnumerateArray()).ToList();
        Assert.All(items, i => Assert.NotEmpty(i.GetProperty("resources").EnumerateArray()));
        Assert.Equal(CareerCatalog.RoleSkills["Backend Developer"].Length, plan.GetProperty("totalItems").GetInt32());
        // Week 1 starts on this week's first day and each week is 7 days.
        var first = weeks[0];
        Assert.Equal(AcademicService.StartOfWeek(DateTime.Today), first.GetProperty("start").GetDateTime().Date);
        Assert.Equal(6, (first.GetProperty("end").GetDateTime() - first.GetProperty("start").GetDateTime()).Days);

        var firstItem = items[0];
        var id = firstItem.GetProperty("id").GetInt32();
        (await client.PutAsJsonAsync($"/api/grad/roadmap/{id}",
            new { status = "Completed", notes = "Built a small API and read the official tutorial end to end." })).EnsureSuccessStatusCode();

        var rebuilt = await CareerTestHelpers.Json(client.PostAsJsonAsync("/api/graduate/skill-plan", new { hoursPerWeek = 20 }));
        var finished = rebuilt.GetProperty("unscheduled").EnumerateArray().Single(i => i.GetProperty("id").GetInt32() == id);
        Assert.Equal("Completed", finished.GetProperty("status").GetString());
        var skill = firstItem.GetProperty("skill").GetString();
        Assert.DoesNotContain(rebuilt.GetProperty("weeks").EnumerateArray().SelectMany(w => w.GetProperty("items").EnumerateArray()),
            i => i.GetProperty("skill").GetString() == skill);

        var next = await CareerTestHelpers.Json(client.GetAsync("/api/graduate/skill-plan/next"));
        Assert.NotEqual(skill, next.GetProperty("item").GetProperty("skill").GetString());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(41)]
    public async Task Plan_RejectsHoursOutOfRange(int hours)
    {
        var response = await CareerTestHelpers.NewGraduate(factory).PostAsJsonAsync("/api/graduate/skill-plan", new { hoursPerWeek = hours });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Plan_IsPrivateToItsOwner()
    {
        var owner = CareerTestHelpers.NewGraduate(factory);
        await CareerTestHelpers.Json(owner.PostAsJsonAsync("/api/graduate/skill-plan", new { hoursPerWeek = 6 }));
        var other = await CareerTestHelpers.Json(CareerTestHelpers.NewGraduate(factory).GetAsync("/api/graduate/skill-plan"));
        Assert.Equal(0, other.GetProperty("totalItems").GetInt32());
    }
}
