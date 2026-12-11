namespace UniSphere.Api.Dtos;

// Doctor profile (/api/doctor/profile)

public record DoctorProfileDto(
    int Id,
    string FirstName, string? MiddleName, string LastName,
    string FullName,
    int? UniversityId,
    string Email, string? Address, string PhoneNumber,
    string? UniversityName, string Department,
    string? Specialization,
    string? AvatarUrl,
    IReadOnlyList<DoctorProfileCourseDto> Courses);

public record DoctorProfileCourseDto(
    int CourseId, string Code, string CatalogTitle,
    string? DisplayTitle, string Semester, int EnrolledCount);

public record UpdateDoctorProfileRequest(string? AvatarUrl);

public record SetCourseDisplayTitleRequest(string? DisplayTitle);

// Doctor dashboard (/api/doctor/dashboard)

public record DoctorDashboardDto(
    string DoctorName,
    int CourseCount,
    int StudentCount,
    double? AverageGradePoints,
    double? AverageAttendance,
    IReadOnlyList<DoctorCourseSummaryDto> Courses,
    IReadOnlyList<DoctorAlertDto> Alerts,
    IReadOnlyList<DoctorAnnouncementDto> RecentAnnouncements);

public record DoctorCourseSummaryDto(
    int CourseId, string Code, string Title, string Track, int Credits, string Semester,
    int StudentCount, double? AverageGradePoints, double? AverageAttendance);

public record DoctorCourseDetailDto(
    int Id, string Code, string Title, string Description,
    string Track, int Credits, string Semester, string Department, int? AcademicYear);

// Doctor course students (/api/doctor/courses/{id}/students)

public record DoctorStudentDto(
    int EnrollmentId, int StudentId, string FullName, string Email,
    string Department, int? AcademicYear,
    string GradeLetter, double GradePoints, int AttendancePercent, string Status,
    string Major = "");

// Doctor course analytics (/api/doctor/courses/{id}/analytics)

public record GradeBucketDto(string Label, int Count);

public record AttendanceBucketDto(string Label, int Count);

public record DoctorAlertDto(
    int StudentId, int? EnrollmentId, string StudentName, string Reason, string Severity);

public record DoctorCourseAnalyticsDto(
    int CourseId, string Code, string Title,
    int EnrollmentCount, int GradedCount,
    double? AverageGradePoints, double? AverageAttendance,
    IReadOnlyList<GradeBucketDto> GradeDistribution,
    IReadOnlyList<AttendanceBucketDto> AttendanceDistribution,
    IReadOnlyList<DoctorAlertDto> Alerts);

// Doctor materials (/api/doctor/courses/{id}/materials)

public record DoctorMaterialDto(
    int Id, int CourseId, string Title, string Type, string Description,
    string Content, string? FileUrl, DateTime? DeadlineUtc, DateTime CreatedAtUtc,
    bool HasUploadedFile = false,
    string? UploadedFileName = null,
    long? UploadedFileSizeBytes = null);

public record CreateDoctorMaterialRequest(
    string Title, string Type, string? Description, string? Content,
    string? FileUrl, DateTime? DeadlineUtc)
{
    public int CourseId { get; init; }
}

public record UpdateDoctorMaterialRequest(
    string Title, string Type, string? Description, string? Content,
    string? FileUrl, DateTime? DeadlineUtc);

public record MaterialUploadResultDto(string FileUrl, string FileName, long SizeBytes);

// Doctor announcements (/api/doctor/courses/{id}/announcements)

public record DoctorAnnouncementDto(
    int Id, int? CourseId, string? CourseName, string Title, string Body,
    string? Category, DateTime CreatedAtUtc,
    bool IsMine = false);

public record CreateCourseAnnouncementRequest(string Title, string Body, string? Category);

// Admin: doctor <-> course assignments (/api/course-assignments)

public record CourseAssignmentDto(
    int Id, int CourseId, string CourseCode, string CourseTitle,
    int DoctorUserId, string DoctorName, DateTime AssignedAtUtc);

public record CreateCourseAssignmentRequest(int DoctorUserId, int CourseId);

// Doctor course requests: Status is Teaching, Pending, Approved, Rejected or null (not asked yet).
public record DoctorCourseOptionDto(int CourseId, string Code, string Title, int? AcademicYear, string? Status);
public record CreateCourseRequestsRequest(IReadOnlyList<int>? CourseIds);
public record CourseRequestDto(int Id, int CourseId, string CourseCode, string CourseTitle,
    int DoctorUserId, string DoctorName, string? DoctorSpecialization, DateTime RequestedAtUtc);

// AI teaching assistant (/api/doctor/ai)

public record QuizGenerationRequest(int CourseId, int? MaterialId, int QuestionCount = 5, IReadOnlyList<string>? AvoidQuestions = null);

public record GeneratedQuestionDto(
    string Question, IReadOnlyList<string> Options, int CorrectIndex,
    string Explanation, string? Reference);

public record QuizGenerationResponse(
    string Provider, string Model, IReadOnlyList<GeneratedQuestionDto> Questions, bool IsDraft);

public record SummarizeRequest(int CourseId, int MaterialId);

public record LectureSummaryDto(
    int MaterialId, string Title, string Summary, string Provider, string Model);

public record LectureQuestionRequest(int CourseId, string Question);

public record LectureAnswerDto(
    string Answer, IReadOnlyList<string> Sources, bool Grounded, string Provider, string Model);

public record PendingDoctorDto(int Id, string FullName, string Email, string? Specialization, string Department,
    string? UniversityName, DateTime CreatedAtUtc);
