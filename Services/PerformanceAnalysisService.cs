using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;

namespace UniSphere.Api.Services;

public class PerformanceAnalysisService
{
    private readonly AppDbContext _db;
    private readonly IPerformanceModel _model;
    private readonly PerformanceModelWeights _weights;
    public PerformanceAnalysisService(AppDbContext db, IPerformanceModel model, PerformanceModelWeights weights)
    {
        _db = db;
        _model = model;
        _weights = weights;
    }

    public async Task<PerformanceAnalysisDto?> AnalyzeAsync(int userId)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || user.IsDeleted) return null;

        var enrollments = await _db.Enrollments.AsNoTracking()
            .Include(e => e.Course)
            .Where(e => e.UserId == userId && e.Semester == "Current")
            .OrderBy(e => e.Id)
            .ToListAsync();

        var records = await _db.SemesterRecords.AsNoTracking()
            .Where(r => r.UserId == userId).ToListAsync();
        var current = records.FirstOrDefault(r => r.IsCurrent);
        var previous = records.Where(r => !r.IsCurrent).OrderByDescending(r => r.Id).FirstOrDefault();

        var weekStart = AcademicService.StartOfWeek(DateTime.Today);
        var planItems = await _db.StudyPlanItems.AsNoTracking()
            .Where(i => i.UserId == userId && i.Date >= weekStart && i.Date < weekStart.AddDays(7))
            .ToListAsync();

        // Courses without a grade yet would count as zeros, so the average uses graded courses only.
        var graded = enrollments.Where(AcademicService.IsGraded).ToList();
        var avgPoints = graded.Count == 0 ? 0 : graded.Average(e => e.GradePoints);
        var avgAtt = enrollments.Count == 0 ? 0 : enrollments.Average(e => (double)e.AttendancePercent);
        var completion = planItems.Count == 0 ? 0 : (double)planItems.Count(i => i.IsDone) / planItems.Count;
        var hours = planItems.Sum(i => (double)i.Hours);
        var trend = current is null || previous is null ? 0 : Math.Round(current.Gpa - previous.Gpa, 2);
        var currentGpa = current?.Gpa ?? Math.Round(avgPoints, 2);

        var output = _model.Analyze(new PerformanceModelInput(
            Math.Round(avgPoints, 2), Math.Round(avgAtt, 1), Math.Round(completion, 3),
            hours, trend, enrollments.Count, previous is not null, planItems.Count > 0), currentGpa);

        var strengths = new List<string>();
        var weaknesses = new List<string>();
        var recommendations = new List<string>();
        var courseRisks = new List<PerformanceCourseRiskDto>();

        foreach (var e in enrollments)
        {
            var title = e.Course?.Title ?? $"Course {e.CourseId}";
            if (!AcademicService.IsGraded(e))
            {
                var lowAttendance = e.AttendancePercent < 90;
                courseRisks.Add(new PerformanceCourseRiskDto(title,
                    lowAttendance ? "NeedsAttention" : "OnTrack",
                    $"No grade yet; attendance {e.AttendancePercent}%."));
                if (lowAttendance)
                {
                    weaknesses.Add($"{title}: Attendance {e.AttendancePercent}% below 90%.");
                    if (recommendations.Count < 4)
                        recommendations.Add($"Raise attendance in {title} — every session counts toward your grade.");
                }
                continue;
            }

            var status = AcademicService.ComputeStatus(e.GradePoints, e.AttendancePercent);
            var courseRisk = status == "Needs Attention" ? "AtRisk" : status == "Good" && e.GradePoints < 3.3 ? "NeedsAttention" : "OnTrack";
            var reason = status == "Excellent"
                ? $"{e.GradeLetter} with {e.AttendancePercent}% attendance."
                : status == "Good" && e.AttendancePercent < 90
                    ? $"Solid {e.GradeLetter}, room to push attendance from {e.AttendancePercent}%."
                    : status == "Good"
                        ? $"Solid {e.GradeLetter} — push toward an A- with focused revision."
                        : e.GradePoints < 3.0 && e.AttendancePercent < 90
                        ? $"Grade {e.GradeLetter} below B and attendance {e.AttendancePercent}% below 90%."
                        : e.GradePoints < 3.0
                            ? $"Grade {e.GradeLetter} below B."
                            : $"Attendance {e.AttendancePercent}% below 90%.";
            courseRisks.Add(new PerformanceCourseRiskDto(title, courseRisk, reason));

            if (status == "Excellent")
                strengths.Add($"{title}: {e.GradeLetter} with {e.AttendancePercent}% attendance.");
            else if (e.AttendancePercent < 90)
                weaknesses.Add($"{title}: Attendance {e.AttendancePercent}% below 90%.");
            else if (e.GradePoints < 3.0)
                weaknesses.Add($"{title}: Grade {e.GradeLetter} below B.");
            else if (e.GradePoints < 3.3)
                weaknesses.Add($"{title}: Grade {e.GradeLetter}, just at the B line.");
            // B+ and above with good attendance is not a weakness; it only gets a recommendation below.

            if (status != "Excellent" && recommendations.Count < 4)
            {
                if (e.GradePoints < 3.0)
                    recommendations.Add($"Add 2 hours/week for {title} (currently {e.GradeLetter}).");
                else if (e.AttendancePercent < 90)
                    recommendations.Add($"Raise attendance in {title} — every session counts toward your grade.");
                else
                    recommendations.Add($"Push {title} from {e.GradeLetter} toward an A- with focused revision.");
            }
        }

        if (completion < 0.7 && planItems.Count > 0)
        {
            var pending = planItems.Count(i => !i.IsDone);
            recommendations.Insert(0, $"Finish {pending} pending study-plan items to lift completion above 70%.");
        }
        if (hours < _weights.TargetStudyHoursPerWeek)
            recommendations.Add($"Block {Math.Ceiling(_weights.TargetStudyHoursPerWeek - hours)} more hours this week to hit the {_weights.TargetStudyHoursPerWeek:0.#}h target.");

        var predictedGpa = Math.Round(currentGpa + output.PredictedGpaDelta, 2);
        return new PerformanceAnalysisDto(
            output.RiskLevel, predictedGpa, output.Confidence, output.Score,
            strengths, weaknesses,
            recommendations.Take(4).ToList(),
            courseRisks, output.Factors);
    }

    public async Task<bool> HasEnrollmentsAsync(int userId) =>
        await _db.Enrollments.AnyAsync(e => e.UserId == userId);

    public async Task<IReadOnlyList<AtRiskStudentDto>> GetAtRiskStudentsAsync()
    {
        var users = await _db.Users.AsNoTracking()
            .Where(u => !u.IsDeleted && u.IsActive && (u.Role == UserRole.Student || u.Role == UserRole.Graduate))
            .OrderBy(u => u.Id)
            .ToListAsync();

        var result = new List<AtRiskStudentDto>();
        foreach (var u in users)
        {
            if (!await HasEnrollmentsAsync(u.Id)) continue;
            var analysis = await AnalyzeAsync(u.Id);
            if (analysis is null || analysis.RiskLevel != "AtRisk") continue;
            result.Add(new AtRiskStudentDto(u.Id, u.FullName, u.Email,
                string.IsNullOrWhiteSpace(u.Department) ? u.Major : u.Department,
                analysis.RiskLevel, analysis.Score, analysis.PredictedGpa));
        }
        return result.OrderBy(r => r.Score).ToList();
    }

    public async Task<IReadOnlyList<GpaTrendPointDto>> GetGpaTrendAsync(int userId)
    {
        var records = await _db.SemesterRecords.AsNoTracking()
            .Where(r => r.UserId == userId)
            .OrderBy(r => r.Id)
            .ToListAsync();
        return records.Select(r => new GpaTrendPointDto(r.Label, r.Gpa)).ToList();
    }
}
