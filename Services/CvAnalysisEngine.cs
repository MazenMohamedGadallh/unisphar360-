using UniSphere.Api.Dtos;

namespace UniSphere.Api.Services;

/// <summary>
/// CV analysis by the UniSphere CV model (cv-model/), measured against the standard of the graduate's target field.
/// The section parser adds the skills it recognises; the job description fit is computed here.
/// </summary>
public sealed class CvAnalysisEngine(ICvModelClient model)
{
    public const string ProviderName = "UniSphere CV model";

    public async Task<(CvAnalysisEvidence Result, string ProviderName, string Model)> AnalyzeAsync(
        string cvText, string? targetField, CancellationToken ct, string? jobDescription = null)
    {
        var m = await model.AnalyzeAsync(cvText, targetField, ct);
        var evidence = CvSectionParser.Parse(cvText);
        var result = new CvAnalysisEvidence(
            m.Assessment,
            Math.Clamp(m.Score, 0, 100),
            m.Strengths,
            m.Weaknesses,
            m.Suggestions,
            [],
            [.. m.MissingTerms.Take(12)],
            evidence.TechnicalSkills,
            evidence.SoftSkills,
            m.Sections,
            evidence.Risks,
            ProviderName,
            m.ModelVersion,
            false)
        {
            ScoreBreakdown = [.. m.Breakdown.Select(b => new CvScoreItem(b.Criterion, b.Points, b.Max, b.Reason))],
            JobFit = Fit(cvText, jobDescription),
            Field = new CvFieldInsight(
                m.PredictedField, m.Field, (int)Math.Round(m.FieldProbability * 100),
                [.. m.TopFields.Select(f => new CvFieldShare(f.Field, (int)Math.Round(f.Probability * 100)))],
                m.MatchedTerms, m.MissingTerms, m.ModelAccuracy, m.RequestedField, m.FieldMatchedBy)
        };
        return (result, ProviderName, m.ModelVersion);
    }

    /// <summary>Job-specific fit, kept apart from the general score. "Not evidenced" is not "does not have".</summary>
    public static CvJobFit? Fit(string cvText, string? jobDescription)
    {
        var required = CareerCatalog.DetectSkills(jobDescription);
        if (required.Count == 0) return null;
        var found = required.Where(s => CareerCatalog.MatchesSkill(s, cvText)).ToArray();
        return new CvJobFit((int)Math.Round(found.Length * 100.0 / required.Count), found, [.. required.Except(found)]);
    }
}

public sealed record CvAnalysisEvidence(
    string OverallAssessment,
    int ScorePercent,
    IReadOnlyList<string> Strengths,
    IReadOnlyList<string> Weaknesses,
    IReadOnlyList<string> Suggestions,
    IReadOnlyList<KeywordRewrite> Rewrites,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string> TechnicalSkills,
    IReadOnlyList<string> SoftSkills,
    IReadOnlyList<string> Sections,
    IReadOnlyList<string> ParsingRisks,
    string ProviderName,
    string Model,
    bool IsDeterministicFallback)
{
    public int? AiScore { get; init; }
    public IReadOnlyList<CvScoreItem>? ScoreBreakdown { get; init; }
    public CvJobFit? JobFit { get; init; }
    public CvFieldInsight? Field { get; init; }
}

public sealed record CvScoreItem(string Criterion, int Points, int Max, string Reason);

public sealed record CvJobFit(int FitPercent, IReadOnlyList<string> Evidenced, IReadOnlyList<string> NotEvidenced);

public sealed record CvFieldShare(string Field, int Percent);

/// <summary>Which field the CV reads as, which field it was measured against, and that field's key terms.</summary>
public sealed record CvFieldInsight(
    string PredictedField, string Field, int FieldPercent, IReadOnlyList<CvFieldShare> TopFields,
    IReadOnlyList<string> MatchedTerms, IReadOnlyList<string> MissingTerms, double? ModelAccuracy,
    string? RequestedField = null, string FieldMatchedBy = "cv"); // FieldMatchedBy: exact | closest | unrecognised | cv
