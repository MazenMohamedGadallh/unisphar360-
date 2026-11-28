using UniSphere.Api.Controllers;
using UniSphere.Api.Services;

namespace UniSphere.Api.Components;

// Shapes of the Career Journey endpoints that return anonymous objects (GraduateCareerController).
public sealed record GradSkillGapView(string Target, int EvidencedPercent, List<SkillStatus> Skills, List<string> Roles);
public sealed record GradReportView(ReadinessSnapshot Current, List<ReadinessSnapshot> History);
public sealed record GradLabView(List<string> Skills, int PassScore, List<LabAttemptDto> Attempts);
public sealed record GradProjectCheck(string Name, bool Ok, string Tip);
public sealed record GradProjectView(
    int Id, string Title, string Description, string? Problem, string? Technologies, string? Role,
    string? Outcomes, string? Skills, string? GitHubUrl, string? DemoUrl, bool Complete, List<GradProjectCheck> Checks);
public sealed record GradReportedSkill(string Name, string? Level);
public sealed record GradDnaView(
    DnaReport? Report, bool Stale, List<GradReportedSkill> ReportedSkills, List<string> CvSkills,
    List<string> VerifiedSkills, List<ReadinessDimension> Readiness);

public sealed record GradCvHistoryRow(string FileName, UniSphere.Api.Dtos.CvAnalysisDto Analysis);

public static class GradUi
{
    public static string Date(DateTime utc) => utc.ToLocalTime().ToString("MMM d, yyyy");
    public static string StatusTone(string status) => status switch { "completed" => "good", "active" => "info", _ => "" };
}
