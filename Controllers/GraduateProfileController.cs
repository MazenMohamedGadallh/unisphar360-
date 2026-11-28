using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;
using UniSphere.Api.Services;

namespace UniSphere.Api.Controllers;

[ApiController]
[Authorize(Roles = "Graduate")]
[Route("api/grad/profile")]
public class GraduateProfileController(
    GraduateProfileService profiles,
    CvFileService cvs,
    CvAnalysisEngine cvEngine,
    ICvModelClient cvModel,
    AppDbContext db,
    IValidator<GraduateProfileUpdateRequest> profileValidator,
    IValidator<GraduateSkillCreateRequest> skillValidator,
    IValidator<ProfileEntryCreateRequest> entryValidator) : ControllerBase
{
    private int UserId => User.GetUserId();

    [HttpGet]
    public async Task<ActionResult<GraduateProfileDto>> Get() => await profiles.GetProfileAsync(UserId);

    [HttpPut]
    public async Task<ActionResult<GraduateProfileDto>> Update(GraduateProfileUpdateRequest request)
    {
        var validation = await profileValidator.ValidateAsync(request);
        if (!validation.IsValid) return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        return await profiles.UpdateAsync(UserId, request);
    }

    [HttpGet("completion")]
    public async Task<ActionResult<ProfileCompletionDto>> Completion() =>
        await profiles.GetCompletionAsync(UserId);

    // Career calibration onboarding

    [HttpGet("/api/graduate/profile/onboarding")]
    public async Task<ActionResult<OnboardingStatusDto>> Onboarding() => await profiles.GetOnboardingAsync(UserId);

    [HttpPost("/api/graduate/profile/onboarding")]
    public async Task<IActionResult> CompleteOnboarding(OnboardingRequest request)
    {
        try
        {
            return Ok(await profiles.CompleteOnboardingAsync(UserId, request));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    // Skills

    [HttpPost("skills")]
    public async Task<ActionResult<GraduateSkillDto>> AddSkill(GraduateSkillCreateRequest request)
    {
        var validation = await skillValidator.ValidateAsync(request);
        if (!validation.IsValid) return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        return Ok(await profiles.AddSkillAsync(UserId, request));
    }

    [HttpDelete("skills/{id:int}")]
    public async Task<IActionResult> RemoveSkill(int id) =>
        await profiles.RemoveSkillAsync(UserId, id) ? NoContent() : NotFound();

    // Profile entries

    [HttpPost("entries")]
    public async Task<ActionResult<ProfileEntryDto>> AddEntry(ProfileEntryCreateRequest request)
    {
        var validation = await entryValidator.ValidateAsync(request);
        if (!validation.IsValid) return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        return Ok(await profiles.AddEntryAsync(UserId, request));
    }

    [HttpPut("entries/{id:int}")]
    public async Task<IActionResult> UpdateEntry(int id, ProfileEntryCreateRequest request)
    {
        var validation = await entryValidator.ValidateAsync(request);
        if (!validation.IsValid) return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        return await profiles.UpdateEntryAsync(UserId, id, request) ? NoContent() : NotFound();
    }

    [HttpDelete("entries/{id:int}")]
    public async Task<IActionResult> RemoveEntry(int id) =>
        await profiles.RemoveEntryAsync(UserId, id) ? NoContent() : NotFound();

    // CV management

    [HttpPost("cv")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadCv(IFormFile file)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { error = "Please attach a CV file." });
        try
        {
            await using var stream = file.OpenReadStream();
            return Ok(await cvs.UploadAsync(UserId, file.FileName ?? "cv", file.ContentType, stream));
        }
        catch (CvUploadException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("cv")]
    public async Task<ActionResult<IReadOnlyList<CvDocumentDto>>> ListCv() => Ok(await cvs.ListAsync(UserId));

    [HttpDelete("cv/{id:int}")]
    public async Task<IActionResult> DeleteCv(int id) =>
        await cvs.DeleteAsync(UserId, id) ? NoContent() : NotFound();

    [HttpPut("cv/{id:int}/manual-text")]
    public async Task<IActionResult> SaveCvManualText(int id, [FromBody] CvManualTextRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text)) return BadRequest(new { error = "Text cannot be empty." });
        try
        {
            return Ok(await cvs.SaveManualTextAsync(UserId, id, request.Text));
        }
        catch (CvUploadException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    [HttpPost("cv/{id:int}/analyze")]
    public async Task<IActionResult> AnalyzeCv(int id, [FromBody] CvAnalyzeRequest? request)
    {
        var cv = await cvs.GetAsync(UserId, id);
        if (cv is null) return NotFound(new { error = "CV not found for this account." });
        var text = await cvs.GetEffectiveTextAsync(cv);
        if (string.IsNullOrWhiteSpace(text))
            return UnprocessableEntity(new
            {
                error = "No readable text for this CV yet. Upload a text-based file or enter the CV text manually before analyzing."
            });

        try
        {
            var (data, providerName, model) = await cvEngine.AnalyzeAsync(
                text, request?.TargetField, HttpContext.RequestAborted, request?.JobDescription);

            var analysis = new CvAnalysis
            {
                CvDocumentId = cv.Id,
                OverallAssessment = data.OverallAssessment,
                ScorePercent = data.ScorePercent,
                StrengthsJson = JsonSerializer.Serialize(data.Strengths),
                WeaknessesJson = JsonSerializer.Serialize(data.Weaknesses),
                SuggestionsJson = JsonSerializer.Serialize(data.Suggestions),
                RewritesJson = JsonSerializer.Serialize(data.Rewrites),
                KeywordsJson = JsonSerializer.Serialize(data.Keywords),
                ReportJson = JsonSerializer.Serialize(data),
                ProviderName = providerName,
                Model = model,
                CreatedAtUtc = DateTime.UtcNow
            };
            db.CvAnalyses.Add(analysis);
            await db.SaveChangesAsync();

            return Ok(new CvAnalysisDto(
                analysis.Id, analysis.CvDocumentId, analysis.OverallAssessment, analysis.ScorePercent,
                data.Strengths, data.Weaknesses, data.Suggestions,
                [.. data.Rewrites.Select(r => new KeywordRewrite(r.Original, r.Rewritten, r.Why ?? ""))],
                data.Keywords, providerName, model, analysis.CreatedAtUtc,
                data.TechnicalSkills, data.SoftSkills, data.Sections, data.ParsingRisks,
                data.IsDeterministicFallback, data.AiScore, data.ScoreBreakdown, data.JobFit, data.Field));
        }
        catch (CvModelException ex)
        {
            var status = ex.Status is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.UnprocessableEntity ? 422 : 503;
            return Problem(title: "CV model", detail: ex.Message, statusCode: status);
        }
    }

    /// <summary>The fields the CV model can measure a CV against.</summary>
    [HttpGet("cv/fields")]
    public async Task<IActionResult> CvFields()
    {
        try { return Ok(await cvModel.FieldsAsync(HttpContext.RequestAborted)); }
        catch (CvModelException ex) { return Problem(title: "CV model", detail: ex.Message, statusCode: 503); }
    }

    [HttpGet("cv-history")]
    public async Task<IActionResult> CvHistory()
    {
        var rows = await db.CvAnalyses.AsNoTracking().Include(a => a.CvDocument)
            .Where(a => a.CvDocument!.UserId == UserId)
            .OrderByDescending(a => a.CreatedAtUtc).Take(30).ToListAsync();
        return Ok(rows.Select(a => new { fileName = a.CvDocument!.FileName, analysis = MapAnalysis(a) }));
    }

    [HttpGet("cv/{id:int}/analyses")]
    public async Task<IActionResult> GetCvAnalyses(int id)
    {
        var cv = await cvs.GetAsync(UserId, id);
        if (cv is null) return NotFound(new { error = "CV not found for this account." });

        var analyses = await db.CvAnalyses.AsNoTracking()
            .Where(a => a.CvDocumentId == id)
            .OrderByDescending(a => a.CreatedAtUtc).ToListAsync();
        return Ok(analyses.Select(MapAnalysis).ToList());
    }

    internal static CvAnalysisDto MapAnalysis(CvAnalysis a)
    {
        CvAnalysisEvidence? report = null;
        if (!string.IsNullOrWhiteSpace(a.ReportJson) && a.ReportJson != "{}")
        {
            try { report = JsonSerializer.Deserialize<CvAnalysisEvidence>(a.ReportJson, JsonOpts); }
            catch (JsonException) { report = null; }
        }

        return new CvAnalysisDto(a.Id, a.CvDocumentId, a.OverallAssessment, a.ScorePercent,
            DeserializeList(a.StrengthsJson), DeserializeList(a.WeaknessesJson), DeserializeList(a.SuggestionsJson),
            [.. JsonSerializer.Deserialize<List<KeywordRewrite>>(a.RewritesJson, JsonOpts) ?? []],
            DeserializeList(a.KeywordsJson), a.ProviderName, a.Model, a.CreatedAtUtc,
            report?.TechnicalSkills, report?.SoftSkills, report?.Sections, report?.ParsingRisks,
            report?.IsDeterministicFallback ?? false, report?.AiScore, report?.ScoreBreakdown, report?.JobFit, report?.Field);
    }

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    internal static List<string> DeserializeList(string json) =>
        JsonSerializer.Deserialize<List<string>>(json, JsonOpts) ?? [];
}

public record CvManualTextRequest(string Text);
