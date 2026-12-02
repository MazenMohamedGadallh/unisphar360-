using UniSphere.Api.Services;

namespace UniSphere.Api.Tests;

/// <summary>Stands in for cv-model/service.py. A CV containing MODEL-DOWN behaves as if the service were not running.</summary>
public sealed class FakeCvModel : ICvModelClient
{
    public static readonly string[] Fields = ["Data Science", "DotNet Developer", "Information Technology", "Python Developer"];

    public Task<CvModelResult> AnalyzeAsync(string text, string? targetField, CancellationToken ct)
    {
        if (text.Contains("MODEL-DOWN")) throw new CvModelException("The CV model is not running.");
        // Like the real model: an exact field name is used, anything else falls back to the CV's own field.
        var exact = Fields.FirstOrDefault(f => f.Equals(targetField?.Trim(), StringComparison.OrdinalIgnoreCase));
        var field = exact ?? "Information Technology";
        var how = string.IsNullOrWhiteSpace(targetField) ? "cv" : exact is null ? "unrecognised" : "exact";
        return Task.FromResult(new CvModelResult(
            $"Measured against the {field} standard.", 74, "Information Technology", field, 0.61,
            [new("Information Technology", 0.61), new("Python Developer", 0.2), new("Data Science", 0.1)],
            [new("Keywords", 30, 40, "Covers 75%."), new("Fit with the field", 20, 20, "61%."), new("Experience section", 0, 6, "No heading found for it.")],
            ["sql", "javascript"], ["docker", "linux"], ["Summary", "Education", "Projects"],
            ["Shows field keywords: sql, javascript."], ["No clear Experience section heading."], ["If they are true for you, mention: docker, linux."],
            "unisphere-cv-model-1", 0.9, string.IsNullOrWhiteSpace(targetField) ? null : targetField.Trim(), how));
    }

    public Task<IReadOnlyList<string>> FieldsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(Fields);
}
