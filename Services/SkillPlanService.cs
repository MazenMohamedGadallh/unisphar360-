using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Models;

namespace UniSphere.Api.Services;

public sealed record SkillPlanItemDto(
    int Id, string Skill, string Title, int? Hours, string Status, string? Notes, DateTime? CompletedAtUtc,
    int? WeekStart, int? WeekEnd, IReadOnlyList<LearningResource> Resources);

public sealed record SkillPlanWeekDto(int Week, DateTime Start, DateTime End, IReadOnlyList<SkillPlanItemDto> Items);

public sealed record SkillPlanDto(
    string Target, DateTime? StartDate, int TotalHours, int CompletedItems, int TotalItems,
    IReadOnlyList<SkillPlanWeekDto> Weeks, IReadOnlyList<SkillPlanItemDto> Unscheduled);

public sealed record SkillPlanRequest(int HoursPerWeek, string? Role);

/// <summary>Turns the skill gap into a week-by-week learning plan with free resources for each skill.</summary>
public sealed class SkillPlanService(AppDbContext db, CareerEvidenceService evidence)
{
    public const string Origin = "SkillPlan";
    public const int MinHours = 2, MaxHours = 40;

    /// <summary>Learning a skill from scratch takes longer than proving one the graduate already claims.</summary>
    public static int EstimateHours(SkillStatus s) =>
        s.Evidence == "Not evidenced" ? (s.Priority == "High" ? 10 : 8) : 4;

    /// <summary>Packs items into weeks in order; an item longer than the week's free time continues into the next week.</summary>
    public static IReadOnlyList<(string Skill, int Hours, int WeekStart, int WeekEnd)> Schedule(
        IEnumerable<(string Skill, int Hours)> items, int hoursPerWeek)
    {
        var result = new List<(string, int, int, int)>();
        var used = 0;
        foreach (var (skill, hours) in items)
        {
            var start = used / hoursPerWeek + 1;
            used += hours;
            var end = (used - 1) / hoursPerWeek + 1;
            result.Add((skill, hours, start, end));
        }
        return result;
    }

    public async Task<SkillPlanDto> GenerateAsync(int userId, SkillPlanRequest request)
    {
        if (request.HoursPerWeek is < MinHours or > MaxHours)
            throw new ArgumentException($"Choose between {MinHours} and {MaxHours} hours a week.");
        var role = string.IsNullOrWhiteSpace(request.Role) ? null
            : CareerCatalog.RoleSkills.Keys.FirstOrDefault(k => k.Equals(request.Role.Trim(), StringComparison.OrdinalIgnoreCase))
              ?? throw new ArgumentException("Unknown role.");

        var e = await evidence.GatherAsync(userId);
        var gap = await evidence.SkillGapAsync(e, role is null ? null : CareerCatalog.RoleSkills[role], role);
        var items = await db.RoadmapItems.Where(r => r.UserId == userId && r.Category == "Skill").ToListAsync();

        // Rebuilding keeps finished work; only open plan items are replaced.
        db.RoadmapItems.RemoveRange(items.Where(i => i.Origin == Origin && i.Status != "Completed"));
        var kept = items.Where(i => i.Origin != Origin || i.Status == "Completed").ToList();
        var done = kept.Where(i => i.Status == "Completed").Select(i => SkillOf(i.Title)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Finished items leave the week grid: their weeks belong to the old plan's dates.
        foreach (var finished in kept.Where(i => i.Status == "Completed"))
            (finished.PlanWeekStart, finished.PlanWeekEnd) = (null, null);

        var todo = gap.Skills.Where(s => !s.Verified && !done.Contains(s.Skill)).Select(s => (s.Skill, EstimateHours(s))).ToList();
        var startDate = AcademicService.StartOfWeek(DateTime.Today);
        var order = 0;
        foreach (var (skill, hours, weekStart, weekEnd) in Schedule(todo, request.HoursPerWeek))
        {
            // A skill the graduate already added by hand is placed in the plan instead of duplicated.
            var item = kept.FirstOrDefault(i => i.Status != "Completed" && SkillOf(i.Title).Equals(skill, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                item = new RoadmapItem { UserId = userId, Title = $"Learn {skill}", Category = "Skill", Origin = Origin };
                db.RoadmapItems.Add(item);
            }
            item.PlanHours = hours;
            item.PlanWeekStart = weekStart;
            item.PlanWeekEnd = weekEnd;
            item.SortOrder = order++;
            item.TargetDate = startDate.AddDays(7 * weekEnd - 1);
            item.CreatedAtUtc = item.Id == 0 ? DateTime.UtcNow : item.CreatedAtUtc;
        }
        await db.SaveChangesAsync();
        return await GetAsync(userId, gap.Target);
    }

    public async Task<SkillPlanDto> GetAsync(int userId, string? target = null)
    {
        var items = await db.RoadmapItems.AsNoTracking()
            .Where(r => r.UserId == userId && r.Category == "Skill")
            .OrderBy(r => r.PlanWeekStart == null).ThenBy(r => r.PlanWeekStart).ThenBy(r => r.SortOrder).ThenBy(r => r.Id)
            .ToListAsync();
        target ??= (await evidence.GatherAsync(userId)).TargetRole;

        var planned = items.Where(i => i.PlanWeekStart is not null).ToList();
        // Week 1 is the week the plan was made, so dates stay put when the page is opened later.
        DateTime? start = planned.Count == 0 ? null
            : planned.Min(i => i.TargetDate!.Value.AddDays(1 - 7 * i.PlanWeekEnd!.Value));
        var weeks = planned.Count == 0 ? [] : Enumerable.Range(1, planned.Max(i => i.PlanWeekEnd!.Value))
            .Select(w => new SkillPlanWeekDto(w, start!.Value.AddDays(7 * (w - 1)), start.Value.AddDays(7 * w - 1),
                [.. planned.Where(i => i.PlanWeekStart <= w && i.PlanWeekEnd >= w).Select(Map)]))
            .ToList();
        return new SkillPlanDto(target, start, planned.Sum(i => i.PlanHours ?? 0),
            items.Count(i => i.Status == "Completed"), items.Count, weeks,
            [.. items.Where(i => i.PlanWeekStart is null).Select(Map)]);
    }

    /// <summary>The first open item of the plan, for the dashboard.</summary>
    public async Task<SkillPlanItemDto?> NextAsync(int userId)
    {
        var item = await db.RoadmapItems.AsNoTracking()
            .Where(r => r.UserId == userId && r.Category == "Skill" && r.Status != "Completed")
            .OrderBy(r => r.PlanWeekStart == null).ThenBy(r => r.PlanWeekStart).ThenBy(r => r.SortOrder).ThenBy(r => r.Id)
            .FirstOrDefaultAsync();
        return item is null ? null : Map(item);
    }

    public static string SkillOf(string title) =>
        title.StartsWith("Learn ", StringComparison.OrdinalIgnoreCase) ? title[6..].Trim() : title.Trim();

    private static SkillPlanItemDto Map(RoadmapItem i)
    {
        var skill = SkillOf(i.Title);
        return new SkillPlanItemDto(i.Id, skill, i.Title, i.PlanHours, i.Status, i.Notes, i.CompletedAtUtc,
            i.PlanWeekStart, i.PlanWeekEnd, SkillResources.For(skill));
    }
}
