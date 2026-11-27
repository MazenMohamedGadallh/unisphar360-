using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniSphere.Api.Dtos;
using UniSphere.Api.Services;

namespace UniSphere.Api.Controllers;

[Authorize(Roles = "Student")]
[ApiController]
[Route("api/student")]
public class LessonController(LessonService lessons) : ControllerBase
{
    private int MeId => User.GetUserId();

    [HttpGet("topics/{topicId:int}/lesson")]
    public async Task<ActionResult<TopicLessonDto>> Lesson(int topicId, CancellationToken ct) =>
        await lessons.GetLessonAsync(MeId, topicId, ct) is { } lesson ? Ok(lesson) : NotFound();

    [HttpPost("topics/{topicId:int}/quiz")]
    public async Task<ActionResult<StudentQuizDto>> TopicQuiz(int topicId, CancellationToken ct) =>
        Reply(await lessons.StartTopicQuizAsync(MeId, topicId, ct));

    [HttpPost("subjects/{courseId:int}/level-exam")]
    public async Task<ActionResult<StudentQuizDto>> LevelExam(int courseId, CancellationToken ct) =>
        Reply(await lessons.StartLevelExamAsync(MeId, courseId, ct));

    [HttpPost("quizzes/{quizId:int}/submit")]
    public async Task<ActionResult<QuizResultDto>> Submit(int quizId, [FromBody] SubmitQuizRequest req, CancellationToken ct) =>
        Reply(await lessons.SubmitAsync(MeId, quizId, req, ct));

    private ActionResult<T> Reply<T>((T? Value, string? Error) result) where T : class =>
        result.Value is not null ? Ok(result.Value)
        : result.Error is not null ? Conflict(new { message = result.Error })
        : NotFound();
}
