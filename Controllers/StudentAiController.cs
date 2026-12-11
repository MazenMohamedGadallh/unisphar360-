using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Services;

namespace UniSphere.Api.Controllers;

[Authorize(Roles = "Student")]
[ApiController]
[Route("api/student/ai")]
public class StudentAiController(AppDbContext db, GraduateAiService ai) : ControllerBase
{
    private int MeId => User.GetUserId();

    // Matches the 12,000-character cut in GraduateAiService.GeneratePracticeQuizAsync.
    private const int QuizTextBudget = 11500;

    [HttpGet("courses")]
    public async Task<ActionResult<IReadOnlyList<DoctorCourseSummaryDto>>> Courses(CancellationToken ct)
    {
        var courseIds = await db.Enrollments.AsNoTracking()
            .Where(e => e.UserId == MeId)
            .Select(e => e.CourseId)
            .Distinct().ToListAsync(ct);

        var courses = await db.Courses.AsNoTracking()
            .Where(c => courseIds.Contains(c.Id))
            .OrderBy(c => c.Code)
            .Select(c => new DoctorCourseSummaryDto(c.Id, c.Code, c.Title, c.Department, c.Credits,
                c.Semester ?? "", 0, null, null))
            .ToListAsync(ct);
        return Ok(courses);
    }

    [HttpGet("courses/{courseId:int}/materials")]
    public async Task<ActionResult<IReadOnlyList<DoctorMaterialDto>>> Materials(int courseId, CancellationToken ct)
    {
        var enrolled = await db.Enrollments.AsNoTracking().AnyAsync(e => e.UserId == MeId && e.CourseId == courseId, ct);
        if (!enrolled) return NotFound();

        var materials = await db.CourseMaterials.AsNoTracking()
            .Where(m => m.CourseId == courseId)
            .OrderBy(m => m.Title)
            .Select(m => new DoctorMaterialDto(m.Id, m.CourseId, m.Title, m.Type, m.Description ?? "",
                m.Content ?? "", m.FileUrl, m.DeadlineUtc, m.CreatedAtUtc,
                m.StoredFileName != null, m.OriginalFileName, m.FileSizeBytes))
            .ToListAsync(ct);
        return Ok(materials);
    }

    [HttpPost("quiz")]
    public async Task<ActionResult<QuizGenerationResponse>> Quiz([FromBody] QuizGenerationRequest req, CancellationToken ct)
    {
        if (req.CourseId <= 0) return BadRequest(new { message = "Select a course." });
        var enrolled = await db.Enrollments.AsNoTracking().AnyAsync(e => e.UserId == MeId && e.CourseId == req.CourseId, ct);
        if (!enrolled) return NotFound();

        var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == req.CourseId, ct);
        if (course is null) return NotFound();

        var materialQuery = db.CourseMaterials.AsNoTracking().Where(m => m.CourseId == req.CourseId);
        if (req.MaterialId.HasValue) materialQuery = materialQuery.Where(m => m.Id == req.MaterialId.Value);
        var materials = (await materialQuery.OrderBy(m => m.CreatedAtUtc)
                .Select(m => new { m.Title, Text = !string.IsNullOrWhiteSpace(m.Content) ? m.Content : m.Description ?? "" })
                .ToListAsync(ct))
            .Where(m => m.Text.Trim().Length >= 80).ToList();
        if (materials.Count == 0) return BadRequest(new { message = req.MaterialId.HasValue
            ? "The selected material does not contain enough text to generate a grounded quiz."
            : "This course has no available lecture material yet." });

        // Every lecture gets an equal share of the text the AI reads, so later lectures are not cut off.
        var share = QuizTextBudget / materials.Count;
        var content = string.Join("\n\n", materials.Select(m =>
            $"## {m.Title}\n{(m.Text.Length > share ? m.Text[..share] : m.Text)}"));
        var title = materials.Count == 1 ? materials[0].Title : $"All lectures ({materials.Count})";

        try
        {
            var (quiz, meta) = await ai.GeneratePracticeQuizAsync(course.Title, title, content,
                Math.Clamp(req.QuestionCount, 1, 15), ct, MeId, req.AvoidQuestions);
            var questions = quiz.Questions.Select(q => new GeneratedQuestionDto(q.Question,
                q.Options, q.CorrectIndex, q.Explanation,
                string.IsNullOrWhiteSpace(q.Reference) ? title : q.Reference)).ToArray();
            return Ok(new QuizGenerationResponse(meta.ProviderName, meta.Model, questions, IsDraft: true));
        }
        catch (ChatProviderException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = ex.Message });
        }
        catch (OperationCanceledException) { throw; }
    }
}
