namespace UniSphere.Api.Services;

public enum SubjectKind { Calculation, Theory, Mixed }

public sealed record Difficulty(int Score, IReadOnlyList<string> Reasons);

// How hard a subject is for one student, from fixed rules only, so the same inputs always give the same plan.
// D = 40*G + 30*M + 15*C + 15*F, clamped to 0..100.
public static class DifficultyRules
{
    public const int DefaultDailyMinutes = 180;
    public const int MinMinutesPerSubject = 15;
    public const int MinutesPerTopic = 30;

    private static readonly string[] CalculationWords =
    {
        "math", "calculus", "physics", "statistic", "probability", "algebra", "numerical",
        "algorithm", "circuit", "electronic", "signal", "digital logic",
    };

    private static readonly string[] TheoryWords =
    {
        "ethic", "english", "humanit", "human rights", "management", "law", "history", "writing",
        "communication", "psychology", "sociology", "philosophy",
    };

    public static SubjectKind KindOf(string title)
    {
        var t = title.ToLowerInvariant();
        if (CalculationWords.Any(t.Contains)) return SubjectKind.Calculation;
        if (TheoryWords.Any(t.Contains)) return SubjectKind.Theory;
        return SubjectKind.Mixed;
    }

    /// prerequisiteAverage: grade points of this subject's prerequisites the student entered;
    /// overallAverage: of all their previous grades. Either may be null when nothing was entered.
    public static Difficulty Score(string title, int credits, double? prerequisiteAverage, double? overallAverage,
        IReadOnlyCollection<string> tags)
    {
        var reasons = new List<string>();
        var avg = prerequisiteAverage ?? overallAverage;
        var g = avg is double a ? Math.Clamp((4 - a) / 4, 0, 1) : 0.5;
        if (avg is double low && low < 2.7)
            reasons.Add(prerequisiteAverage is null ? "Your previous grades are low" : "Your grades in its prerequisites are low");

        var kind = KindOf(title);
        var memorization = tags.Contains("memorization");
        var calculations = tags.Contains("calculations");
        var m = (kind, memorization, calculations) switch
        {
            (SubjectKind.Theory, true, _) => 1.0,
            (SubjectKind.Calculation, _, true) => 1.0,
            (SubjectKind.Mixed, true, _) or (SubjectKind.Mixed, _, true) => 0.5,
            _ => 0.0,
        };
        if (m == 1.0) reasons.Add(kind == SubjectKind.Theory ? "A lot to memorize" : "A lot of calculations");
        else if (m > 0) reasons.Add(memorization ? "Some memorizing" : "Some calculations");

        var c = Math.Min(Math.Max(credits, 0), 6) / 6.0;
        if (credits >= 4) reasons.Add($"{credits} credit hours");

        var f = tags.Contains("slow_understanding") ? 1.0 : 0.0;
        if (f > 0) reasons.Add("You like to take your time to understand");

        var score = (int)Math.Round(Math.Clamp(40 * g + 30 * m + 15 * c + 15 * f, 0, 100), MidpointRounding.AwayFromZero);
        return new Difficulty(score, reasons);
    }

    /// Splits the daily time across subjects in proportion to their difficulty, at least 15 minutes each, in steps of 5.
    public static IReadOnlyList<int> SplitMinutes(IReadOnlyList<int> scores, int totalMinutes = DefaultDailyMinutes)
    {
        if (scores.Count == 0) return Array.Empty<int>();
        var spare = Math.Max(0, totalMinutes - MinMinutesPerSubject * scores.Count);
        var sum = scores.Sum(s => Math.Max(s, 0));
        return scores.Select(s =>
        {
            var share = sum == 0 ? spare / (double)scores.Count : spare * Math.Max(s, 0) / (double)sum;
            return MinMinutesPerSubject + (int)Math.Round(share / 5) * 5;
        }).ToList();
    }

    /// How many subjects fit in a day so each gets real time (about 45 minutes).
    public static int SubjectsPerDay(int subjects, int totalMinutes = DefaultDailyMinutes) =>
        Math.Min(subjects, Math.Max(1, totalMinutes / 45));

    private static readonly DateTime RotationStart = new(2026, 1, 1);

    /// Which subjects (indexes into scores) come up on this day. Smooth weighted round robin from a fixed start date:
    /// harder subjects come up on more days, every subject comes back, and the same day always gives the same answer.
    public static IReadOnlyList<int> PickForDay(IReadOnlyList<int> scores, DateTime day, int totalMinutes = DefaultDailyMinutes)
    {
        var perDay = SubjectsPerDay(scores.Count, totalMinutes);
        if (perDay >= scores.Count) return Enumerable.Range(0, scores.Count).ToList();

        var weights = scores.Select(s => Math.Max(s, 1)).ToArray();
        var total = (double)weights.Sum();
        var current = new double[scores.Count];
        var days = Math.Max(0, (day.Date - RotationStart).Days);
        List<int> picked = new();
        for (var d = 0; d <= days; d++)
        {
            for (var i = 0; i < current.Length; i++) current[i] += weights[i];
            picked = Enumerable.Range(0, current.Length)
                .OrderByDescending(i => current[i]).ThenBy(i => i)
                .Take(perDay).ToList();
            foreach (var i in picked) current[i] -= total / perDay;
        }
        return picked.OrderBy(i => i).ToList();
    }

    // shortcut: a fixed 30 minutes per topic, until we measure how long students really take.
    public static int TopicsFor(int minutes) => Math.Max(1, minutes / MinutesPerTopic);
}
