using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Services;

namespace UniSphere.Api.Controllers;

[Authorize(Roles = "Student")]
[ApiController]
[Route("api/[controller]")]
public class CareerController : ControllerBase
{
    public const int PathCount = 4;
    private const string Passed = "Passed", InProgress = "In progress", NotTaken = "Not taken";

    private readonly AppDbContext _db;
    public CareerController(AppDbContext db) => _db = db;

    /// Career paths ranked by the skills the student's own courses teach, with the courses that close each gap.
    [HttpGet("plan")]
    public async Task<ActionResult<StudentCareerPlanDto>> GetPlan(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return NotFound();

        var enrolled = await _db.Enrollments.AsNoTracking()
            .Where(e => e.UserId == userId)
            .Select(e => new { e.CourseId, e.Course!.Code, e.Course.Title, e.Course.Description, e.Semester, e.GradeLetter, e.GradePoints })
            .ToListAsync(ct);
        var courses = enrolled
            .GroupBy(e => e.CourseId)
            .Select(g =>
            {
                // A passed attempt wins over a later retake still in progress.
                var status = g.Any(e => e.GradeLetter != "" && e.GradePoints >= PeopleImporter.PassedGradePoints) ? Passed
                    : g.Any(e => e.Semester == "Current") ? InProgress : NotTaken;
                var e = g.First();
                return (Dto: new CareerCourseDto(e.CourseId, e.Code, e.Title, status), Skills: CareerCatalog.CourseSkills(e.Title, e.Description));
            })
            .ToList();

        var enrolledIds = courses.Select(c => c.Dto.CourseId).ToHashSet();
        var others = await _db.Courses.AsNoTracking()
            .Where(c => user.UniversityId.HasValue && c.UniversityId == user.UniversityId && !enrolledIds.Contains(c.Id))
            .EligibleForStudent(user)
            .OrderBy(c => c.Code)
            .Select(c => new { c.Id, c.Code, c.Title, c.Description })
            .ToListAsync(ct);
        courses.AddRange(others.Select(c => (new CareerCourseDto(c.Id, c.Code, c.Title, NotTaken), CareerCatalog.CourseSkills(c.Title, c.Description))));

        var have = SkillsOf(courses.Where(c => c.Dto.Status == Passed).SelectMany(c => c.Skills));
        var learning = SkillsOf(courses.Where(c => c.Dto.Status == InProgress).SelectMany(c => c.Skills));
        learning.ExceptWith(have);

        var paths = CareerCatalog.RoleSkills
            .Select(role =>
            {
                var skills = role.Value
                    .Select(s => new CareerSkillDto(s, have.Contains(s) ? "Have" : learning.Contains(s) ? "Learning" : "Missing"))
                    .ToList();
                var gaps = skills.Where(s => s.Status != "Have").Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var next = courses
                    .Where(c => c.Dto.Status != Passed && c.Skills.Any(gaps.Contains))
                    .OrderBy(c => c.Dto.Status == InProgress ? 0 : 1)
                    .ThenByDescending(c => c.Skills.Count(gaps.Contains))
                    .Select(c => c.Dto)
                    .Take(3)
                    .ToList();
                var description = CareerCatalog.RoleDescriptions.GetValueOrDefault(role.Key, "");
                return new CareerPathDto(role.Key, description, CareerCatalog.MatchPercent(role.Value, have, learning), skills, next);
            })
            .OrderByDescending(p => p.MatchPercent).ThenBy(p => p.Title)
            .Take(PathCount)
            .ToList();

        var ordered = courses.Select(c => c.Dto)
            .OrderBy(c => c.Status == InProgress ? 0 : c.Status == Passed ? 1 : 2).ThenBy(c => c.Code)
            .ToList();
        return new StudentCareerPlanDto(have.Order().ToList(), learning.Order().ToList(), paths, ordered);
    }

    private static HashSet<string> SkillsOf(IEnumerable<string> skills) => new(skills, StringComparer.OrdinalIgnoreCase);
}
