using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniSphere.Api.Dtos;
using UniSphere.Api.Services;

namespace UniSphere.Api.Controllers;

[Authorize(Roles = "Student")]
[ApiController]
[Route("api/student/today")]
public class TodayController(DailyStudyService daily) : ControllerBase
{
    private int MeId => User.GetUserId();

    [HttpGet]
    public Task<TodayPlanDto> Get(CancellationToken ct) =>
        daily.GetTodayAsync(MeId, DateTime.Today, ct);

    [HttpGet("history")]
    public Task<List<ProgressEventDto>> History(CancellationToken ct) =>
        daily.GetHistoryAsync(MeId, ct);

    [HttpPost("quiz")]
    public async Task<ActionResult<DailyQuizDto>> Quiz(CancellationToken ct)
    {
        try
        {
            return Ok(await daily.GenerateQuizAsync(MeId, DateTime.Today, ct));
        }
        catch (ChatProviderException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = ex.Message });
        }
    }

    [HttpPost("mistakes")]
    public async Task<IActionResult> Mistakes([FromBody] RecordMistakesRequest req, CancellationToken ct) =>
        Ok(new { reviewsAdded = await daily.RecordMistakesAsync(MeId, req.MaterialIds ?? Array.Empty<int>(), DateTime.Today, ct) });
}
