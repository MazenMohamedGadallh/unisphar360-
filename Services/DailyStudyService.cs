using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;

namespace UniSphere.Api.Services;

/// The student's day: topics from each subject, with time split by how hard the subject is for them,
/// reviews of yesterday's mistakes, and a short self-test.
public class DailyStudyService
{
    public const string ReviewNote = "Review";
    private const int QuizQuestions = 5;
    private const int QuizMaterials = 2;

    private readonly AppDbContext _db;
    private readonly TopicService _topics;
    private readonly GraduateAiService _ai;

    public DailyStudyService(AppDbContext db, TopicService topics, GraduateAiService ai)
    {
        _db = db;
        _topics = topics;
        _ai = ai;
    }

    public async Task<TodayPlanDto> GetTodayAsync(int userId, DateTime today, CancellationToken ct)
    {
        today = today.Date;
        var subjects = await SubjectsForTodayAsync(userId, today, ct);

        var items = await _db.StudyPlanItems.AsNoTracking()
            .Where(i => i.UserId == userId && i.Date == today && i.MaterialId != null && i.Note == ReviewNote)
            .OrderByDescending(i => i.ReviewLevel).ThenBy(i => i.Id)
            .ToListAsync(ct);

        var materialIds = items.Select(i => i.MaterialId!.Value).Distinct().ToList();
        var materials = await _db.CourseMaterials.AsNoTracking()
            .Where(m => materialIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Title, m.CourseId, CourseTitle = m.Course!.Title })
            .ToDictionaryAsync(m => m.Id, ct);

        var rows = items
            .Where(i => materials.ContainsKey(i.MaterialId!.Value))
            .Select(i =>
            {
                var m = materials[i.MaterialId!.Value];
                return new TodayPlanItemDto(i.Id, m.CourseId, m.CourseTitle, m.Id, m.Title,
                    i.Hours, i.IsDone, i.ReviewLevel > 0);
            })
            .ToList();

        // A study day is one with a done review or a mastered topic.
        var since = today.AddDays(-90);
        var reviewDates = await _db.StudyPlanItems.AsNoTracking()
            .Where(i => i.UserId == userId && i.IsDone && i.MaterialId != null && i.Date > since && i.Date <= today)
            .Select(i => i.Date)
            .ToListAsync(ct);
        var sinceUtc = since.ToUniversalTime();
        var topicDates = (await _db.TopicProgress.AsNoTracking()
                .Where(p => p.UserId == userId && p.MasteredAtUtc > sinceUtc)
                .Select(p => p.MasteredAtUtc)
                .ToListAsync(ct))
            .Select(d => DateTime.SpecifyKind(d, DateTimeKind.Utc).ToLocalTime().Date)
            .ToList();
        var studied = reviewDates.Concat(topicDates).ToList();
        var thisWeek = studied.Count(d => d > today.AddDays(-7));
        var done = rows.Count(r => r.IsDone) + subjects.Count(s => s.IsDone);
        return new TodayPlanDto(today, rows, done, Streak(studied, today), thisWeek, subjects);
    }

    /// Everything that earned XP or kept the streak, newest first, with times in server-local time.
    public async Task<List<ProgressEventDto>> GetHistoryAsync(int userId, CancellationToken ct)
    {
        var topics = (await _db.TopicProgress.AsNoTracking()
                .Where(p => p.UserId == userId)
                .Join(_db.CourseTopics.AsNoTracking(), p => p.TopicId, t => t.Id, (p, t) => new { p.MasteredAtUtc, t.Id, t.Title, t.CourseId })
                .Join(_db.Courses.AsNoTracking(), x => x.CourseId, c => c.Id, (x, c) => new { x.MasteredAtUtc, x.Id, x.Title, x.CourseId, CourseTitle = c.Title })
                .ToListAsync(ct))
            .Select(x => new ProgressEventDto(DateTime.SpecifyKind(x.MasteredAtUtc, DateTimeKind.Utc).ToLocalTime(), true, x.Title, x.CourseTitle, x.CourseId, x.Id));
        // Same rule as the streak: any done session tied to a lecture.
        var reviews = (await _db.StudyPlanItems.AsNoTracking()
                .Where(i => i.UserId == userId && i.IsDone && i.MaterialId != null)
                .Join(_db.CourseMaterials.AsNoTracking(), i => i.MaterialId, m => m.Id, (i, m) => new { i.Date, i.Title, m.CourseId, CourseTitle = m.Course!.Title })
                .ToListAsync(ct))
            .Select(x => new ProgressEventDto(x.Date.Date, false, x.Title, x.CourseTitle, x.CourseId, null));
        return topics.Concat(reviews).OrderByDescending(e => e.At).ToList();
    }

    /// Days in a row with at least one studied lesson. Today still counts as open until it ends,
    /// so a streak is not broken just because today's session is not done yet.
    public static int Streak(IEnumerable<DateTime> studiedDates, DateTime today)
    {
        var days = studiedDates.Select(d => d.Date).ToHashSet();
        var day = days.Contains(today.Date) ? today.Date : today.Date.AddDays(-1);
        var streak = 0;
        while (days.Contains(day)) { streak++; day = day.AddDays(-1); }
        return streak;
    }

    // Every current subject gets time in proportion to its difficulty for this student, and its next topics.
    private async Task<List<TodaySubjectDto>> SubjectsForTodayAsync(int userId, DateTime today, CancellationToken ct)
    {
        var tags = StudentProfileService.SplitTags(await _db.StudentProfiles.AsNoTracking()
            .Where(p => p.UserId == userId).Select(p => p.Tags).FirstOrDefaultAsync(ct));
        var current = await _db.Enrollments.AsNoTracking()
            .Where(e => e.UserId == userId && e.Semester == "Current")
            .OrderBy(e => e.CourseId)
            .Select(e => new { e.CourseId, e.Course!.Code, e.Course.Title, e.Course.Credits, e.Course.Prerequisites })
            .ToListAsync(ct);
        if (current.Count == 0) return new();

        var previous = await _db.Enrollments.AsNoTracking()
            .Where(e => e.UserId == userId && e.Semester == "Previous" && e.GradeLetter != "")
            .Select(e => new { e.Course!.Code, e.GradePoints })
            .ToListAsync(ct);
        double? overall = previous.Count > 0 ? previous.Average(p => p.GradePoints) : null;
        var byCode = previous.GroupBy(p => p.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Max(x => x.GradePoints), StringComparer.OrdinalIgnoreCase);

        var difficulties = current.Select(c =>
        {
            var prereq = c.Prerequisites.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(byCode.ContainsKey).Select(code => byCode[code]).ToList();
            return DifficultyRules.Score(c.Title, c.Credits, prereq.Count > 0 ? prereq.Average() : null, overall, tags);
        }).ToList();
        // Only a few subjects a day, so each one gets real time; the others come up on the next days.
        var picked = DifficultyRules.PickForDay(difficulties.Select(d => d.Score).ToList(), today);
        var minutes = DifficultyRules.SplitMinutes(picked.Select(i => difficulties[i].Score).ToList());

        var todayUtc = today.ToUniversalTime();
        var masteredToday = await _db.TopicProgress.AsNoTracking()
            .Where(p => p.UserId == userId && p.MasteredAtUtc >= todayUtc)
            .Join(_db.CourseTopics.AsNoTracking(), p => p.TopicId, t => t.Id, (p, t) => t.CourseId)
            .ToListAsync(ct);

        var result = new List<TodaySubjectDto>();
        for (var k = 0; k < picked.Count; k++)
        {
            var i = picked[k];
            var c = current[i];
            // No AI split here: subjects not split yet link to their page, which prepares the topics.
            var state = await _topics.GetStateAsync(userId, c.CourseId, ct, prepare: false);
            if (state is null) continue;
            var next = state.Ordered.FirstOrDefault(t => t.Id == state.NextTopicId);
            var level = state.Ordered.Count > 0 ? state.Level : LevelRules.Compute(0, state.PassedLevel, -1);
            result.Add(new TodaySubjectDto(c.CourseId, c.Title, difficulties[i].Score, difficulties[i].Reasons, minutes[k],
                DifficultyRules.TopicsFor(minutes[k]), masteredToday.Count(id => id == c.CourseId),
                next?.Id, next?.Title, next?.MaterialId ?? state.Lectures.FirstOrDefault()?.Id,
                TopicService.ToDto(level), c.Code));
        }
        return result.OrderByDescending(s => s.Difficulty).ThenBy(s => s.Title).ToList();
    }

    public async Task<DailyQuizDto> GenerateQuizAsync(int userId, DateTime today, CancellationToken ct)
    {
        var plan = await GetTodayAsync(userId, today, ct);
        // Reviews first: that is where yesterday's mistakes were.
        var picked = plan.Items.Select(i => i.MaterialId)
            .Concat((plan.Subjects ?? Array.Empty<TodaySubjectDto>()).Where(s => s.MaterialId != null).Select(s => s.MaterialId!.Value))
            .Distinct().Take(QuizMaterials).ToList();
        if (picked.Count == 0) return new DailyQuizDto(Array.Empty<DailyQuizQuestionDto>());

        var materials = await _db.CourseMaterials.AsNoTracking()
            .Where(m => picked.Contains(m.Id))
            .Select(m => new { m.Id, m.Title, m.Content, CourseTitle = m.Course!.Title })
            .ToListAsync(ct);

        var questions = new List<DailyQuizQuestionDto>();
        var perMaterial = (int)Math.Ceiling(QuizQuestions / (double)materials.Count);
        foreach (var m in materials)
        {
            var count = Math.Min(perMaterial, QuizQuestions - questions.Count);
            if (count <= 0 || string.IsNullOrWhiteSpace(m.Content)) continue;
            var (quiz, _) = await _ai.GeneratePracticeQuizAsync(m.CourseTitle, m.Title, m.Content, count, ct, userId);
            questions.AddRange(quiz.Questions.Take(count).Select(q => new DailyQuizQuestionDto(
                m.Id, m.CourseTitle, m.Title, q.Question, q.Options, q.CorrectIndex, q.Explanation,
                BestExcerpt(m.Content, q.Question + " " + q.Options[q.CorrectIndex]))));
        }
        return new DailyQuizDto(questions);
    }

    /// Wrong answers come back as reviews: tomorrow the first time, two days later if a review was missed again.
    public async Task<int> RecordMistakesAsync(int userId, IReadOnlyCollection<int> materialIds, DateTime today, CancellationToken ct)
    {
        today = today.Date;
        var ids = materialIds.Distinct().Take(20).ToList();
        if (ids.Count == 0) return 0;

        var allowed = await AllowedMaterialsAsync(userId, ids, ct);
        var added = 0;
        foreach (var m in allowed)
        {
            var pending = await _db.StudyPlanItems.AnyAsync(i => i.UserId == userId && i.MaterialId == m.Id
                && i.Note == ReviewNote && !i.IsDone && i.Date > today, ct);
            if (pending) continue;

            var lastLevel = await _db.StudyPlanItems.AsNoTracking()
                .Where(i => i.UserId == userId && i.MaterialId == m.Id && i.Note == ReviewNote && i.Date <= today)
                .OrderByDescending(i => i.Date)
                .Select(i => (int?)i.ReviewLevel)
                .FirstOrDefaultAsync(ct);
            var level = (lastLevel ?? 0) + 1;
            _db.StudyPlanItems.Add(new StudyPlanItem
            {
                UserId = userId,
                Date = today.AddDays(level == 1 ? 1 : 2),
                Title = $"Review {m.CourseTitle}: {m.Title}",
                Hours = 1,
                Note = ReviewNote,
                MaterialId = m.Id,
                ReviewLevel = level,
            });
            added++;
        }
        await _db.SaveChangesAsync(ct);
        return added;
    }

    private async Task<List<(int Id, string Title, string CourseTitle)>> AllowedMaterialsAsync(
        int userId, List<int> ids, CancellationToken ct)
    {
        var courseIds = await _db.Enrollments.AsNoTracking()
            .Where(e => e.UserId == userId).Select(e => e.CourseId).ToListAsync(ct);
        var rows = await _db.CourseMaterials.AsNoTracking()
            .Where(m => ids.Contains(m.Id) && courseIds.Contains(m.CourseId))
            .Select(m => new { m.Id, m.Title, CourseTitle = m.Course!.Title })
            .ToListAsync(ct);
        return rows.Select(r => (r.Id, r.Title, r.CourseTitle)).ToList();
    }

    /// The paragraph of the lecture that shares the most words with the question and its answer.
    public static string BestExcerpt(string content, string query, int maxLength = 500)
    {
        var words = Words(query);
        var best = content.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => (Text: p, Score: Words(p).Count(words.Contains)))
            .OrderByDescending(p => p.Score)
            .FirstOrDefault().Text ?? "";
        return best.Length <= maxLength ? best : best[..maxLength].TrimEnd() + "…";
    }

    private static HashSet<string> Words(string text) =>
        text.ToLowerInvariant()
            .Split(new[] { ' ', '\n', '\r', '\t', ',', '.', ':', ';', '(', ')', '?', '!', '"', '\'' },
                StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length > 3)
            .ToHashSet();
}
