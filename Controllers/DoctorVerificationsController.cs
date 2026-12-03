using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;
using UniSphere.Api.Services;

namespace UniSphere.Api.Controllers;

// People who signed up as doctors wait here until an admin confirms them, or sends them back to pick another role.
[Authorize(Roles = "Admin")]
[ApiController]
[Route("api/admin/doctor-verifications")]
public class DoctorVerificationsController(AppDbContext db, IUniversityScope scope) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<PendingDoctorDto>> Pending()
    {
        var universityId = (await scope.GetAsync()).UniversityId;
        return await db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Doctor && !u.RoleVerified && !u.IsDeleted)
            .Where(u => universityId == null || u.UniversityId == universityId)
            .OrderBy(u => u.CreatedAtUtc)
            .Select(u => new PendingDoctorDto(u.Id, u.FullName, u.Email, u.Specialization, u.Department,
                db.Universities.Where(x => x.Id == u.UniversityId).Select(x => x.Name).FirstOrDefault(), u.CreatedAtUtc))
            .ToListAsync();
    }

    [HttpPost("{id:int}/confirm")]
    public Task<IActionResult> Confirm(int id) => DecideAsync(id, confirm: true);

    // Not a doctor: back to the Welcome step to pick Student or Graduate.
    [HttpPost("{id:int}/decline")]
    public Task<IActionResult> Decline(int id) => DecideAsync(id, confirm: false);

    private async Task<IActionResult> DecideAsync(int id, bool confirm)
    {
        var universityId = (await scope.GetAsync()).UniversityId;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id && !u.IsDeleted);
        if (user is null || (universityId is not null && user.UniversityId != universityId)) return NotFound();
        if (user.Role != UserRole.Doctor || user.RoleVerified) return Conflict("This account is not waiting for confirmation.");

        if (confirm)
        {
            user.RoleVerified = true;
        }
        else
        {
            user.Role = UserRole.Student;
            user.RoleVerified = true;
            user.UniversityId = null;
            user.Specialization = null;
            foreach (var r in db.CourseRequests.Where(r => r.DoctorUserId == id && r.Status == "Pending"))
                r.Status = "Rejected";
        }
        db.Notifications.Add(new Notification
        {
            UserId = user.Id,
            Title = confirm ? "Doctor account confirmed" : "Doctor account not confirmed",
            Body = confirm
                ? "The administrator confirmed you as a doctor. Pick the courses you teach to get started."
                : "The administrator could not confirm you as a doctor. Pick Student or Graduate to continue."
        });
        db.AuditLogs.Add(new AuditLog
        {
            UserId = User.GetUserId(),
            Method = "POST",
            Path = $"/api/admin/doctor-verifications/{id}/{(confirm ? "confirm" : "decline")}",
            StatusCode = 204
        });
        await db.SaveChangesAsync();
        return NoContent();
    }
}
