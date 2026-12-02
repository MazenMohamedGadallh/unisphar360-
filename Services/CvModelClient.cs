using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace UniSphere.Api.Services;

public sealed class CvModelOptions
{
    public string BaseUrl { get; set; } = "http://localhost:8100";
    public int TimeoutSeconds { get; set; } = 30;
}

public sealed record CvModelBreakdown(string Criterion, int Points, int Max, string Reason);
public sealed record CvFieldMatch(string Field, double Probability);

/// <summary>The cv-model service's /analyze response.</summary>
public sealed record CvModelResult(
    string Assessment, int Score, string PredictedField, string Field, double FieldProbability,
    IReadOnlyList<CvFieldMatch> TopFields, IReadOnlyList<CvModelBreakdown> Breakdown,
    IReadOnlyList<string> MatchedTerms, IReadOnlyList<string> MissingTerms, IReadOnlyList<string> Sections,
    IReadOnlyList<string> Strengths, IReadOnlyList<string> Weaknesses, IReadOnlyList<string> Suggestions,
    string ModelVersion, double? ModelAccuracy, string? RequestedField = null, string FieldMatchedBy = "cv");

/// <summary>The model is not reachable or rejected the request; the message is safe to show the graduate.</summary>
public sealed class CvModelException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
}

public interface ICvModelClient
{
    Task<CvModelResult> AnalyzeAsync(string text, string? targetField, CancellationToken ct);
    Task<IReadOnlyList<string>> FieldsAsync(CancellationToken ct);
}

/// <summary>Calls the UniSphere CV model (cv-model/service.py), a classifier trained in this repository; no external AI API.</summary>
public sealed class CvModelClient(HttpClient http) : ICvModelClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string Down = "The CV model is not running. Start it with cv-model\\run.ps1 and try again.";

    public async Task<CvModelResult> AnalyzeAsync(string text, string? targetField, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("analyze", new { text, targetField }, Json, ct);
            if (!response.IsSuccessStatusCode)
                throw new CvModelException(await DetailAsync(response, ct), response.StatusCode);
            return await response.Content.ReadFromJsonAsync<CvModelResult>(Json, ct)
                ?? throw new CvModelException("The CV model returned an empty result.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new CvModelException(Down);
        }
    }

    public async Task<IReadOnlyList<string>> FieldsAsync(CancellationToken ct)
    {
        try
        {
            return await http.GetFromJsonAsync<List<string>>("fields", Json, ct) ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new CvModelException(Down);
        }
    }

    private static async Task<string> DetailAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String)
                return d.GetString()!;
        }
        catch (JsonException) { }
        return $"The CV model could not analyse this CV (HTTP {(int)response.StatusCode}).";
    }
}
