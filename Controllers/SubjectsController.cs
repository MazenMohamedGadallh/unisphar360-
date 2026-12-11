using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniSphere.Api.Dtos;
using UniSphere.Api.Services;

namespace UniSphere.Api.Controllers;

[Authorize(Roles = "Student")]
[ApiController]
[Route("api/student")]
public class SubjectsController(TopicService topics) : ControllerBase
{
    private int MeId => User.GetUserId();

    [HttpGet("subjects")]
    public Task<IReadOnlyList<SubjectSummaryDto>> Subjects(CancellationToken ct) =>
        topics.GetSubjectsAsync(MeId, ct);

    [HttpGet("subjects/{courseId:int}")]
    public async Task<ActionResult<SubjectMapDto>> Subject(int courseId, CancellationToken ct) =>
        await topics.GetSubjectMapAsync(MeId, courseId, ct) is { } map ? Ok(map) : NotFound();

    [HttpGet("topics/{topicId:int}")]
    public async Task<ActionResult<TopicDto>> Topic(int topicId, CancellationToken ct) =>
        await topics.GetTopicAsync(MeId, topicId, ct) is { } topic ? Ok(topic) : NotFound();
}
