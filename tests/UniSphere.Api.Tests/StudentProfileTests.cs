using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

public class StudentProfileTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public StudentProfileTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public void MatchTags_FindsProblemsInEnglishAndArabic()
    {
        Assert.Equal(new[] { "memorization", "focus" },
            StudentProfileService.MatchTags("I can't memorize anything and I lose focus fast"));
        Assert.Equal(new[] { "calculations" }, StudentProfileService.MatchTags("المسائل والحسابات صعبة عليا"));
        Assert.Empty(StudentProfileService.MatchTags("all good"));
    }

    [Fact]
    public async Task Save_StoresSubjectsAndGrades_AndSavingAgainDoesNotDuplicate()
    {
        var (client, userId, courses) = await NewStudentAsync();
        var (a, b, c) = (courses[0], courses[1], courses[2]);

        var first = await client.PutAsJsonAsync("/api/student/profile", new SaveStudentProfileRequest(
            "Get better grades", "I forget what I memorize", new[] { "memorization" },
            new[] { a, b }, new[] { new PreviousGradeDto(c, "B+") }));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var profile = await client.GetFromJsonAsync<StudentProfileDto>("/api/student/profile");
        Assert.True(profile!.Completed);
        Assert.Equal(new[] { "memorization" }, profile.Tags);
        Assert.Equal(new[] { a, b }.OrderBy(x => x), profile.CurrentCourseIds.OrderBy(x => x));
        Assert.Equal("B+", Assert.Single(profile.PreviousGrades).GradeLetter);

        // Course b gets a grade, then the student drops both a and b from their subjects.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var graded = await db.Enrollments.SingleAsync(e => e.UserId == userId && e.CourseId == b && e.Semester == "Current");
            graded.GradeLetter = "A";
            graded.GradePoints = 4;
            await db.SaveChangesAsync();
        }
        var second = await client.PutAsJsonAsync("/api/student/profile", new SaveStudentProfileRequest(
            "Get better grades", "I forget what I memorize", new[] { "memorization" },
            Array.Empty<int>(), new[] { new PreviousGradeDto(c, "A-") }));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        using var check = _factory.Services.CreateScope();
        var rows = await check.ServiceProvider.GetRequiredService<AppDbContext>()
            .Enrollments.AsNoTracking().Where(e => e.UserId == userId).ToListAsync();
        Assert.DoesNotContain(rows, e => e.CourseId == a);              // ungraded and dropped: removed
        Assert.Single(rows, e => e.CourseId == b && e.Semester == "Current"); // graded: kept
        var previous = Assert.Single(rows, e => e.Semester == "Previous");
        Assert.Equal("A-", previous.GradeLetter);
    }

    [Fact]
    public async Task Save_IgnoresOtherUniversities_AndRejectsBadGrades()
    {
        var (client, _, courses) = await NewStudentAsync();
        int foreignCourse;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var other = new University { Name = $"Other U {Guid.NewGuid():N}" };
            db.Universities.Add(other);
            await db.SaveChangesAsync();
            var course = new Course { Code = "OTH101", Title = "Elsewhere", UniversityId = other.Id };
            db.Courses.Add(course);
            await db.SaveChangesAsync();
            foreignCourse = course.Id;
        }

        var bad = await client.PutAsJsonAsync("/api/student/profile", new SaveStudentProfileRequest(
            "", "", null, new[] { courses[0] }, new[] { new PreviousGradeDto(courses[1], "Z") }));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var ok = await client.PutAsJsonAsync("/api/student/profile", new SaveStudentProfileRequest(
            "", "", new[] { "focus", "not-a-tag" }, new[] { courses[0], foreignCourse }, null));
        var profile = await ok.Content.ReadFromJsonAsync<StudentProfileDto>();
        Assert.Equal(new[] { courses[0] }, profile!.CurrentCourseIds);
        Assert.Equal(new[] { "focus" }, profile.Tags);
    }

    [Fact]
    public async Task SetSchool_LetsAGoogleSignUpPickItsUniversityOnce()
    {
        var (client, _, courses) = await NewStudentAsync(withUniversity: false);
        Assert.Empty((await client.GetFromJsonAsync<List<StudentCatalogCourseDto>>("/api/student/profile/catalog"))!);

        var universityId = await UniversityOfCourseAsync(courses[0]);
        var bad = await client.PutAsJsonAsync("/api/student/profile/school", new SetStudentSchoolRequest(universityId, 9, "Engineering"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var ok = await client.PutAsJsonAsync("/api/student/profile/school", new SetStudentSchoolRequest(universityId, 2, "Engineering"));
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        Assert.Equal(3, (await client.GetFromJsonAsync<List<StudentCatalogCourseDto>>("/api/student/profile/catalog"))!.Count);

        var again = await client.PutAsJsonAsync("/api/student/profile/school", new SetStudentSchoolRequest(universityId, 3, "Business"));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    private async Task<int> UniversityOfCourseAsync(int courseId)
    {
        using var scope = _factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Courses.FindAsync(courseId))!.UniversityId!.Value;
    }

    private async Task<(HttpClient Client, int UserId, int[] Courses)> NewStudentAsync(bool withUniversity = true)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var uni = new University { Name = $"Profile U {Guid.NewGuid():N}" };
        db.Universities.Add(uni);
        await db.SaveChangesAsync();
        var courses = Enumerable.Range(1, 3)
            .Select(i => new Course { Code = $"PRF{i}{Random.Shared.Next(100, 999)}", Title = $"Profile course {i}", UniversityId = uni.Id })
            .ToList();
        db.Courses.AddRange(courses);
        var email = $"profile.{Guid.NewGuid():N}@unisphere.edu";
        var user = new User
        {
            FirstName = "Profile", LastName = "Student", FullName = "Profile Student", Email = email,
            PhoneNumber = "0100000000", Address = "Cairo", Gender = "Male", Age = 20,
            Major = "Computer Science", Department = "Computer Science", AcademicYear = 2,
            UniversityId = withUniversity ? uni.Id : null, Role = UserRole.Student, PasswordHash = PasswordService.Hash("Student123!"),
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var client = _factory.AuthedClient(await _factory.LoginAsync(email, "Student123!"));
        return (client, user.Id, courses.Select(c => c.Id).ToArray());
    }
}
