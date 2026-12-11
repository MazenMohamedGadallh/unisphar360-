namespace UniSphere.Api.Models;

/// One topic of a lecture. Lectures are split once and shared by every student of the course.
public class CourseTopic
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public int MaterialId { get; set; }
    public int OrderIndex { get; set; }
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";   // the lecture text of this topic, not rewritten
}

/// A topic the student mastered (passed its quiz at 100%). One point each.
public class TopicProgress
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int TopicId { get; set; }
    public DateTime MasteredAtUtc { get; set; } = DateTime.UtcNow;
}

/// Highest level exam the student passed in a subject (0 = none yet).
public class StudentCourseLevel
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int CourseId { get; set; }
    public int PassedLevel { get; set; }
}
