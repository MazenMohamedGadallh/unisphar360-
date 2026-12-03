using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniSphere.Api.Dtos;
using UniSphere.Api.Services;

namespace UniSphere.Api.Controllers;

[Authorize(Roles = "Student")]
[ApiController]
[Route("api/student/profile")]
public class StudentProfileController(StudentProfileService profiles) : ControllerBase
{
    private int MeId => User.GetUserId();

    [HttpGet]
    public async Task<ActionResult<StudentProfileDto>> Get(CancellationToken ct) =>
        await profiles.GetAsync(MeId, ct) is { } dto ? Ok(dto) : NotFound();

    [HttpGet("catalog")]
    public Task<IReadOnlyList<StudentCatalogCourseDto>> Catalog(CancellationToken ct) =>
        profiles.CatalogAsync(MeId, ct);

    [HttpPost("tags")]
    public Task<IReadOnlyList<string>> Tags([FromBody] TagTextRequest req, CancellationToken ct) =>
        profiles.SuggestTagsAsync(req.Text, ct);

    [HttpPut("school")]
    public async Task<IActionResult> SetSchool([FromBody] SetStudentSchoolRequest req, CancellationToken ct) =>
        await profiles.SetSchoolAsync(MeId, req, ct) is { } error ? BadRequest(new { message = error }) : NoContent();

    [HttpPut]
    public async Task<ActionResult<StudentProfileDto>> Save([FromBody] SaveStudentProfileRequest req, CancellationToken ct)
    {
        var (profile, error) = await profiles.SaveAsync(MeId, req, ct);
        return error is not null ? BadRequest(new { message = error }) : Ok(profile);
    }
}
