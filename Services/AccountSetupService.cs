using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;

namespace UniSphere.Api.Services;

/// The setup a new account must finish before using the site, one step per role.
public class AccountSetupService(AppDbContext db, TokenService tokens)
{
    public const string WelcomeRoute = "/welcome";
    public const string PendingDoctorRoute = "/doctor/pending";

    /// The page the user has to finish next, or null when setup is done.
    public async Task<string?> NextStepAsync(int userId, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.Role == UserRole.Admin) return null;
        if (user.UniversityId is null) return WelcomeRoute;

        return user.Role switch
        {
            UserRole.Student when !await db.StudentProfiles.AnyAsync(p => p.UserId == userId && p.CompletedAtUtc != null, ct)
                => "/student/onboarding",
            UserRole.Graduate when !await db.GraduateProfiles.AnyAsync(p => p.UserId == userId && p.HasCompletedOnboarding, ct)
                => "/graduate/onboarding",
            UserRole.Doctor when !user.RoleVerified => PendingDoctorRoute,
            // A doctor is set up once they teach a course or are waiting on a course request.
            UserRole.Doctor when !await db.CourseAssignments.AnyAsync(a => a.DoctorUserId == userId, ct)
                                 && !await db.CourseRequests.AnyAsync(r => r.DoctorUserId == userId && r.Status != "Rejected", ct)
                => "/doctor/onboarding",
            _ => null
        };
    }

    /// First step for accounts created without a university (Google sign-up): pick role, university and role details.
    /// Returns a fresh session, since the role is part of the token.
    public async Task<(AuthResponse? Session, string? Error)> CompleteSignupAsync(int userId, CompleteSignupRequest req, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return (null, "Account not found.");
        if (user.Role == UserRole.Admin || user.UniversityId is not null)
            return (null, "Your account is already set up. An administrator can change it.");
        if (!RegistrationRules.TryParseUserType(req.Role, out var type))
            return (null, "Pick Student, Doctor or Graduate.");
        if (!await db.Universities.AnyAsync(u => u.Id == req.UniversityId, ct))
            return (null, "Pick a university from the list.");

        var department = (req.Department ?? "").Trim();
        if (department.Length > 100) return (null, "Department is too long.");
        switch (type)
        {
            case UserType.Student:
                if (req.AcademicYear is not (>= 1 and <= 5)) return (null, "Academic year must be between 1 and 5.");
                if (department.Length == 0) return (null, "Pick your department.");
                break;
            case UserType.Doctor:
                if (string.IsNullOrWhiteSpace(req.Specialization)) return (null, "Write what you teach (your specialization).");
                if (req.Specialization.Trim().Length > 150) return (null, "Specialization is too long.");
                break;
            case UserType.Graduate:
                if (string.IsNullOrWhiteSpace(req.GraduatedFrom)) return (null, "Write where you graduated from.");
                if (req.GraduatedFrom.Trim().Length > 200) return (null, "Graduated from is too long.");
                if (req.GraduationYear is not { } year || year < 1950 || year > DateTime.UtcNow.Year)
                    return (null, $"Graduation year must be between 1950 and {DateTime.UtcNow.Year}.");
                if (department.Length == 0) return (null, "Pick your department.");
                break;
        }

        user.Role = RegistrationRules.ToUserRole(type);
        user.RoleVerified = type != UserType.Doctor;
        user.UniversityId = req.UniversityId;
        user.Department = department;
        user.Major = department.Length == 0 ? "Undeclared" : department;
        user.AcademicYear = type == UserType.Student ? req.AcademicYear : null;
        user.Specialization = type == UserType.Doctor ? req.Specialization!.Trim() : null;
        user.GraduatedFrom = type == UserType.Graduate ? req.GraduatedFrom!.Trim() : null;
        user.GraduationYear = type == UserType.Graduate ? req.GraduationYear : null;
        await db.SaveChangesAsync(ct);

        var (token, expires) = tokens.Create(user);
        return (new AuthResponse(token, expires,
            new AuthUserDto(user.Id, user.FullName, user.Email, (int)user.Role, user.Role.ToString(), user.Major, user.AvatarUrl)), null);
    }
}
