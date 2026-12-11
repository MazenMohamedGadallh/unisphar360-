namespace UniSphere.Api.Models;

/// A topic explained in one study style (the student's tags), cached so it is written once.
public class TopicExplanation
{
    public int Id { get; set; }
    public int TopicId { get; set; }
    public string Style { get; set; } = "";
    public string Content { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// A self-test the student takes: on one topic, or the exam of a level.
/// The questions with their answers stay on the server; the student only gets them back graded.
public class StudentQuiz
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int CourseId { get; set; }
    public int? TopicId { get; set; }       // set for a topic quiz
    public int? Level { get; set; }         // set for a level exam
    public string QuestionsJson { get; set; } = "[]";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? SubmittedAtUtc { get; set; }
    public int Correct { get; set; }
    public int Total { get; set; }
}
