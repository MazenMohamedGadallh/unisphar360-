using System.Net;
using System.Net.Http.Json;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

public class InterviewQuestionBankTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public void EveryQuestion_HasAnHttpsSource_AndBanksHaveNoDuplicates()
    {
        foreach (var (bank, questions) in InterviewQuestionBank.Banks)
        {
            Assert.True(questions.Length >= 10, bank);
            Assert.Equal(questions.Length, questions.Select(q => q.Text).Distinct().Count());
            Assert.All(questions, q =>
            {
                Assert.StartsWith("https://", q.SourceUrl);
                Assert.False(string.IsNullOrWhiteSpace(q.SourceTitle));
                Assert.True(q.Text.Length > 15 && (q.Text.EndsWith('?') || q.Text.EndsWith('.')), q.Text);
            });
        }
    }

    [Fact]
    public void Pick_SpreadsOverCategories_WithoutRepeats()
    {
        var picked = InterviewQuestionBank.Pick(InterviewQuestionBank.Competency, 5, new Random(7));
        Assert.Equal(5, picked.Count);
        Assert.Equal(5, picked.Select(q => q.Text).Distinct().Count());
        Assert.Equal(5, picked.Select(q => q.Category).Distinct().Count());
    }

    [Fact]
    public async Task Session_FromCareerSites_KeepsEachQuestionsSource()
    {
        var client = CareerTestHelpers.NewGraduate(factory);
        var session = await CareerTestHelpers.Json(client.PostAsJsonAsync("/api/grad/interview/sessions",
            new { targetRole = "Backend Developer", useAi = true, questionBank = "competency" }));
        Assert.Equal("CareerSites", session.GetProperty("questionSource").GetString());
        Assert.Equal("Behavioral", session.GetProperty("interviewType").GetString());
        var questions = session.GetProperty("questions").EnumerateArray().ToList();
        Assert.Equal(InterviewQuestionBank.SessionSize, questions.Count);
        var bank = InterviewQuestionBank.Banks[InterviewQuestionBank.Competency];
        Assert.All(questions, q =>
        {
            var match = bank.Single(b => b.Text == q.GetProperty("questionText").GetString());
            Assert.Equal(match.SourceUrl, q.GetProperty("sourceUrl").GetString());
        });

        // Reopening the session still shows the sources.
        var reopened = await CareerTestHelpers.Json(client.GetAsync($"/api/grad/interview/sessions/{session.GetProperty("id").GetInt32()}"));
        Assert.All(reopened.GetProperty("questions").EnumerateArray(), q => Assert.StartsWith("https://", q.GetProperty("sourceUrl").GetString()));
    }

    [Fact]
    public async Task UnknownBank_IsRejected()
    {
        var response = await CareerTestHelpers.NewGraduate(factory).PostAsJsonAsync("/api/grad/interview/sessions",
            new { targetRole = "Backend Developer", questionBank = "astrology" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
