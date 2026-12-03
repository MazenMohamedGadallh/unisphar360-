namespace UniSphere.Api.Models;

public class CourseAssignment
{
    public int Id { get; set; }
    public int DoctorUserId { get; set; }
    public int CourseId { get; set; }
    public Course? Course { get; set; }
    public int? AssignedByUserId { get; set; }
    public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;
    public string? DisplayTitle { get; set; }
}

// A doctor asks to teach a course; an admin approves (creates a CourseAssignment) or rejects it.
public class CourseRequest
{
    public int Id { get; set; }
    public int DoctorUserId { get; set; }
    public int CourseId { get; set; }
    public string Status { get; set; } = "Pending"; // Pending | Approved | Rejected
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public int? DecidedByUserId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
}
