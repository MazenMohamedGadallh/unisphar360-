using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace UniSphere.Api.Tests;

public class CvModelTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Body = """

        Experience
        Backend developer at Acme, built REST APIs in C# and SQL for 2,000 users.
        Education
        BSc Computer Science, Helwan University, 2024.
        Skills
        C#, SQL, Git, Docker, JavaScript.
        """;

    private static async Task<int> UploadAsync(HttpClient client, string text)
    {
        text += Body;
        using var form = new MultipartFormDataContent { { new StringContent(text), "file", "cv.txt" } };
        var cv = await CareerTestHelpers.Json(client.PostAsync("/api/grad/profile/cv", form));
        return cv.GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Fields_ComeFromTheModel()
    {
        var fields = await CareerTestHelpers.Json(CareerTestHelpers.NewGraduate(factory).GetAsync("/api/grad/profile/cv/fields"));
        Assert.Equal(FakeCvModel.Fields, fields.EnumerateArray().Select(f => f.GetString()));
    }

    [Fact]
    public async Task ModelDown_Returns503_WithAClearMessage_AndSavesNothing()
    {
        var client = CareerTestHelpers.NewGraduate(factory);
        var id = await UploadAsync(client, "Summary\nMODEL-DOWN backend developer with SQL and Git experience in projects.");
        var response = await client.PostAsJsonAsync($"/api/grad/profile/cv/{id}/analyze", new { });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("CV model is not running", await response.Content.ReadAsStringAsync());
        var history = await CareerTestHelpers.Json(client.GetAsync("/api/grad/profile/cv-history"));
        Assert.Equal(0, history.GetArrayLength());
    }

    [Fact]
    public async Task TypedField_IsKept_AndUnknownOnesFallBackToTheCvField()
    {
        var client = CareerTestHelpers.NewGraduate(factory);
        var id = await UploadAsync(client, "Summary\nBackend developer with SQL and Git experience in several projects.");
        var result = await CareerTestHelpers.Json(client.PostAsJsonAsync($"/api/grad/profile/cv/{id}/analyze", new { targetField = "Astronaut" }));
        var field = result.GetProperty("field");
        Assert.Equal("Astronaut", field.GetProperty("requestedField").GetString());
        Assert.Equal("unrecognised", field.GetProperty("fieldMatchedBy").GetString());
        Assert.Equal(field.GetProperty("predictedField").GetString(), field.GetProperty("field").GetString());
    }

    [Fact]
    public async Task NoField_UsesThePredictedField()
    {
        var client = CareerTestHelpers.NewGraduate(factory);
        var id = await UploadAsync(client, "Summary\nBackend developer with SQL and Git experience in several projects.");
        var result = await CareerTestHelpers.Json(client.PostAsJsonAsync($"/api/grad/profile/cv/{id}/analyze", new { }));
        var field = result.GetProperty("field");
        Assert.Equal(field.GetProperty("predictedField").GetString(), field.GetProperty("field").GetString());
        Assert.Equal(61, field.GetProperty("fieldPercent").GetInt32());
        Assert.Equal(3, field.GetProperty("topFields").GetArrayLength());
    }
}
