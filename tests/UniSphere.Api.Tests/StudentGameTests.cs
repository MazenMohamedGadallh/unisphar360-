using UniSphere.Api.Dtos;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

public class StudentGameTests
{
    private static readonly LevelStateDto Open = new(0, 2, 2, 10, false, false);
    private static readonly LevelStateDto Done = new(2, 25, 0, 0, false, true);

    private static TodaySubjectDto Today(int id, int done, int target, LevelStateDto level) =>
        new(id, "S" + id, 50, Array.Empty<string>(), 30, target, done, 7, "Next", null, level);

    [Fact]
    public void ContinueNow_IsTheFirstUnfinishedSubjectOfToday()
    {
        Assert.Null(StudentGame.ContinueNow(null));
        var plan = new[] { Today(1, 1, 1, Open), Today(2, 0, 1, Done), Today(3, 0, 2, Open), Today(4, 0, 1, Open) };
        Assert.Equal(3, StudentGame.ContinueNow(plan)!.CourseId);
        Assert.Null(StudentGame.ContinueNow(new[] { Today(1, 1, 1, Open) }));
    }

    [Fact]
    public void BehindSchedule_IsTheSoonestDeadlineInTheNextWeekOnAnUnfinishedSubject()
    {
        var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
        SubjectSummaryDto S(int id, LevelStateDto level, DateTime? due) => new(id, "C" + id, "S" + id, level, due is null ? null : "Sheet", due);
        var subjects = new[]
        {
            S(1, Open, now.AddDays(3)),
            S(2, Open, now.AddDays(1)),   // soonest, but it is the Continue now subject
            S(3, Open, now.AddDays(2)),
            S(4, Done, now.AddHours(5)),  // nothing left to study
            S(5, Open, now.AddDays(9)),   // too far away
            S(6, Open, now.AddHours(-2)), // already past
            S(7, Open, null),
        };
        Assert.Equal(3, StudentGame.BehindSchedule(subjects, now, excludeCourseId: 2)!.CourseId);
        Assert.Equal(2, StudentGame.BehindSchedule(subjects, now, excludeCourseId: null)!.CourseId);
        Assert.Null(StudentGame.BehindSchedule(new[] { S(5, Open, now.AddDays(9)) }, now, null));
    }

    [Fact]
    public void LevelLabel_ShowsTheLevelBeingWorkedOn()
    {
        Assert.Equal("LV 1", StudentGame.LevelLabel(new LevelStateDto(0, 0, 0, 10, false, false)));
        Assert.Equal("LV 2", StudentGame.LevelLabel(new LevelStateDto(1, 12, 2, 15, false, false)));
        Assert.Equal("MAX", StudentGame.LevelLabel(new LevelStateDto(2, 25, 0, 0, false, true)));
        Assert.Equal(2, StudentGame.UnlockedLevel(new LevelStateDto(1, 10, 0, 15, false, false)));
    }

    [Fact]
    public void Segments_OnePerTopicOfTheLevel()
    {
        var s = StudentGame.Segments(new LevelStateDto(0, 4, 4, 10, false, false));
        Assert.Equal(10, s.Count);
        Assert.Equal(4, s.Count(x => x));
        Assert.Empty(StudentGame.Segments(new LevelStateDto(0, 0, 0, 0, false, false)));
        Assert.Equal(new[] { true }, StudentGame.Segments(new LevelStateDto(2, 25, 0, 0, false, true)));
    }

    [Fact]
    public void TotalXp_SumsPointsOfAllSubjects()
    {
        Assert.Equal(0, StudentGame.TotalXp(Array.Empty<SubjectSummaryDto>()));
        Assert.Equal(7, StudentGame.TotalXp(new[] {
            new SubjectSummaryDto(1, "A", "A", new LevelStateDto(0, 3, 3, 10, false, false)),
            new SubjectSummaryDto(2, "B", "B", new LevelStateDto(0, 4, 4, 10, false, false)) }));
    }
}
