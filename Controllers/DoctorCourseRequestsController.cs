using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;
using UniSphere.Api.Services;

namespace UniSphere.Api.Controllers;

// A doctor picks the courses they teach; each pick waits for an admin (CourseAssignmentsController approves).
[Authorize(Roles = "Doctor")]
[ApiController]
[Route("api/doctor/course-requests")]
public class DoctorCourseRequestsController(AppDbContext db) : ControllerBase
{
    private const int MaxPerRequest = 20;

    [HttpGet]
    public async Task<IReadOnlyList<DoctorCourseOptionDto>> Options(CancellationToken ct)
    {
        var me = User.GetUserId();
        var universityId = await db.Users.Where(u => u.Id == me).Select(u => u.UniversityId).FirstOrDefaultAsync(ct);
        if (universityId is null) return [];

        var teaching = (await db.CourseAssignments.Where(a => a.DoctorUserId == me).Select(a => a.CourseId).ToListAsync(ct)).ToHashSet();
        // Latest request per course decides its status.
        var requests = (await db.CourseRequests.AsNoTracking().Where(r => r.DoctorUserId == me).ToListAsync(ct))
            .GroupBy(r => r.CourseId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.RequestedAtUtc).First().Status);

        var courses = await db.Courses.AsNoTracking()
            .Where(c => c.UniversityId == universityId)
            .OrderBy(c => c.AcademicYear ?? 99).ThenBy(c => c.Code)
            .Select(c => new { c.Id, c.Code, c.Title, c.AcademicYear })
            .ToListAsync(ct);
        return courses.Select(c => new DoctorCourseOptionDto(c.Id, c.Code, c.Title, c.AcademicYear,
            teaching.Contains(c.Id) ? "Teaching" : requests.GetValueOrDefault(c.Id))).ToList();
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateCourseRequestsRequest req, CancellationToken ct)
    {
        var me = User.GetUserId();
        var ids = (req.CourseIds ?? []).Distinct().ToList();
        if (ids.Count == 0) return BadRequest(new { message = "Pick at least one course." });
        if (ids.Count > MaxPerRequest) return BadRequest(new { message = $"Pick at most {MaxPerRequest} courses at a time." });

        var universityId = await db.Users.Where(u => u.Id == me).Select(u => u.UniversityId).FirstOrDefaultAsync(ct);
        if (universityId is null) return BadRequest(new { message = "Set your university first." });

        // Only courses of the doctor's own university, not already taught or waiting.
        var allowed = await db.Courses.Where(c => ids.Contains(c.Id) && c.UniversityId == universityId).Select(c => c.Id).ToListAsync(ct);
        var busy = (await db.CourseAssignments.Where(a => a.DoctorUserId == me).Select(a => a.CourseId)
            .Concat(db.CourseRequests.Where(r => r.DoctorUserId == me && r.Status == "Pending").Select(r => r.CourseId))
            .ToListAsync(ct)).ToHashSet();
        var fresh = allowed.Where(id => !busy.Contains(id)).ToList();
        if (fresh.Count == 0) return BadRequest(new { message = "Those courses are already yours or waiting for approval." });

        db.CourseRequests.AddRange(fresh.Select(id => new CourseRequest { DoctorUserId = me, CourseId = id }));
        await db.SaveChangesAsync(ct);
        return Ok(new { requested = fresh.Count });
    }
}
