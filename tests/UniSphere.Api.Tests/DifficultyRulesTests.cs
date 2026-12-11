using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

public class DifficultyRulesTests
{
    [Fact]
    public void KindOf_UsesTitleKeywords()
    {
        Assert.Equal(SubjectKind.Calculation, DifficultyRules.KindOf("Calculus II"));
        Assert.Equal(SubjectKind.Calculation, DifficultyRules.KindOf("Data Structures & Algorithms"));
        Assert.Equal(SubjectKind.Theory, DifficultyRules.KindOf("Ethics and Human Rights"));
        Assert.Equal(SubjectKind.Mixed, DifficultyRules.KindOf("Computer Networks"));
    }

    [Fact]
    public void Score_FollowsTheFormula()
    {
        // G = (4-2)/4 = .5, M = 1 (calculation + calculations), C = 3/6, F = 1 -> 20 + 30 + 7.5 + 15 = 72.5
        var hard = DifficultyRules.Score("Calculus I", 3, 2.0, 3.9, new[] { "calculations", "slow_understanding" });
        Assert.Equal(73, hard.Score);
        Assert.Contains("A lot of calculations", hard.Reasons);
        Assert.Contains("Your grades in its prerequisites are low", hard.Reasons);

        // No grades at all -> G = .5; Mixed + memorization -> M = .5; 6+ credits cap at C = 1 -> 20 + 15 + 15 = 50
        Assert.Equal(50, DifficultyRules.Score("Computer Networks", 8, null, null, new[] { "memorization" }).Score);

        // Prerequisites missing -> the overall average is used: A everywhere -> G = 0
        var easy = DifficultyRules.Score("Technical English", 2, null, 4.0, Array.Empty<string>());
        Assert.Equal(5, easy.Score);
        Assert.Empty(easy.Reasons);
    }

    [Fact]
    public void SplitMinutes_IsProportional_WithAFloor()
    {
        var minutes = DifficultyRules.SplitMinutes(new[] { 80, 20, 0 }, 180);
        Assert.Equal(new[] { 125, 40, 15 }, minutes);
        Assert.All(DifficultyRules.SplitMinutes(new[] { 0, 0 }), m => Assert.Equal(90, m));
        // More subjects than time: everyone still gets the 15 minute floor.
        Assert.All(DifficultyRules.SplitMinutes(Enumerable.Repeat(50, 20).ToList()), m => Assert.Equal(15, m));
        Assert.Equal(1, DifficultyRules.TopicsFor(15));
        Assert.Equal(3, DifficultyRules.TopicsFor(100));
    }

    [Fact]
    public void PickForDay_RotatesSubjects_HarderOnesMoreOften()
    {
        var scores = new[] { 80, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 };
        var start = new DateTime(2026, 11, 1);
        var counts = new int[scores.Length];
        for (var d = 0; d < 14; d++)
        {
            var day = DifficultyRules.PickForDay(scores, start.AddDays(d));
            Assert.Equal(4, day.Count);
            Assert.Equal(day, DifficultyRules.PickForDay(scores, start.AddDays(d)));
            foreach (var i in day) counts[i]++;
        }
        Assert.All(counts, c => Assert.True(c > 0));            // every subject comes up within two weeks
        Assert.True(counts[0] > counts.Skip(1).Max());          // the hardest comes up the most
        Assert.Equal(3, DifficultyRules.PickForDay(new[] { 10, 20, 30 }, start).Count);   // few subjects: all of them
    }
}
