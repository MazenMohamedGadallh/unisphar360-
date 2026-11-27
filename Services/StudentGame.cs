using UniSphere.Api.Dtos;

namespace UniSphere.Api.Services;

public static class StudentGame
{
    public static string LevelLabel(LevelStateDto s) => s.Completed ? "MAX" : $"LV {s.Level + 1}";

    public static int UnlockedLevel(LevelStateDto afterPass) => afterPass.Level + 1;

    // Completed is checked first: a finished level has Needed 0 but still shows one lit segment.
    public static IReadOnlyList<bool> Segments(LevelStateDto s)
    {
        if (s.Completed) return new[] { true };
        if (s.Needed <= 0) return Array.Empty<bool>();
        return Enumerable.Range(0, s.Needed).Select(i => i < s.InLevel).ToArray();
    }

    public static int TotalXp(IEnumerable<SubjectSummaryDto> subjects) => subjects.Sum(x => x.Level.Points);

    // "Continue now" on My Subjects: the first subject of today's plan that still has missions to do today.
    public static TodaySubjectDto? ContinueNow(IEnumerable<TodaySubjectDto>? today) =>
        today?.FirstOrDefault(s => !s.IsDone && !s.Level.Completed);

    public const int BehindWindowDays = 7;

    // "Behind schedule": the soonest doctor deadline in the next week on a subject whose current level is not finished.
    public static SubjectSummaryDto? BehindSchedule(IEnumerable<SubjectSummaryDto> subjects, DateTime nowUtc, int? excludeCourseId) =>
        subjects
            .Where(s => s.CourseId != excludeCourseId && !s.Level.Completed && s.NextDueUtc is DateTime due
                        && due > nowUtc && due <= nowUtc.AddDays(BehindWindowDays))
            .OrderBy(s => s.NextDueUtc)
            .FirstOrDefault();
}
