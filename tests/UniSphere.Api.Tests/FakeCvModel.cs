using UniSphere.Api.Services;

namespace UniSphere.Api.Tests;

/// <summary>Stands in for cv-model/service.py. A CV containing MODEL-DOWN behaves as if the service were not running.</summary>
public sealed class FakeCvModel : ICvModelClient
{
    public static readonly string[] Fields = ["Data Science", "DotNet Developer", "Information Technology", "Python Developer"];

    public Task<CvModelResult> AnalyzeAsync(string text, string? targetField, CancellationToken ct)
    {
        if (text.Contains("MODEL-DOWN")) throw new CvModelException("The CV model is not running.");
        if (targetField is not null && !Fields.Contains(targetField))
            throw new CvModelException($"Unknown field: {targetField}", System.Net.HttpStatusCode.BadRequest);
        var field = targetField ?? "Information Technology";
        return Task.FromResult(new CvModelResult(
            $"Measured against the {field} standard.", 74, "Information Technology", field, 0.61,
            [new("Information Technology", 0.61), new("Python Developer", 0.2), new("Data Science", 0.1)],
            [new("Keywords", 30, 40, "Covers 75%."), new("Fit with the field", 20, 20, "61%."), new("Experience section", 0, 6, "No heading found for it.")],
            ["sql", "javascript"], ["docker", "linux"], ["Summary", "Education", "Projects"],
            ["Shows field keywords: sql, javascript."], ["No clear Experience section heading."], ["If they are true for you, mention: docker, linux."],
            "unisphere-cv-model-1", 0.9));
    }

    public Task<IReadOnlyList<string>> FieldsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(Fields);
}
