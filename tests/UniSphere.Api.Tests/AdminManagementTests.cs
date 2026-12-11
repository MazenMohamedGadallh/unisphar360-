using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UniSphere.Api.Data;
using Xunit;

namespace UniSphere.Api.Tests;

// The admin page's write actions: add users, manage courses, message people, remove announcements.
public class AdminManagementTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AdminManagementTests(ApiFactory factory) => _factory = factory;

    private T Db<T>(Func<AppDbContext, T> read)
    {
        using var scope = _factory.Services.CreateScope();
        return read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private int AnyUniversityId() => Db(db => db.Universities.Select(u => u.Id).First());

    [Fact]
    public async Task CreateUser_NewAccountCanSignIn_DuplicateAndWeakPasswordRejected()
    {
        var admin = _factory.AdminClient;
        var email = $"made-{Guid.NewGuid():N}@unisphere.edu";
        var body = new { firstName = "Nour", lastName = "Hany", email, role = "Doctor", password = "Strong#Pass1", universityId = AnyUniversityId() };

        var created = await admin.PostAsJsonAsync("/api/admin/users", body);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var token = await _factory.LoginAsync(email, "Strong#Pass1");
        Assert.False(string.IsNullOrEmpty(token));
        Assert.Equal("Doctor", Db(db => db.Users.Single(u => u.Email == email).Role.ToString()));

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/admin/users", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/users",
            body with { email = $"weak-{Guid.NewGuid():N}@unisphere.edu", password = "short" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/users",
            body with { email = $"role-{Guid.NewGuid():N}@unisphere.edu", role = "4" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _factory.StudentClient.PostAsJsonAsync("/api/admin/users", body)).StatusCode);
    }

    [Fact]
    public async Task Courses_AddEditDelete_AndDuplicateCodeRejected()
    {
        var admin = _factory.AdminClient;
        var uni = AnyUniversityId();
        var code = $"T{Guid.NewGuid():N}"[..10];

        var created = await admin.PostAsJsonAsync("/api/admin/courses", new { code, title = "Testing 101", universityId = uni, credits = 3 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var course = await created.Content.ReadFromJsonAsync<CourseRow>();

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/admin/courses",
            new { code = code.ToLower(), title = "Copy", universityId = uni })).StatusCode);

        var updated = await admin.PutAsJsonAsync($"/api/admin/courses/{course!.Id}",
            new { code, title = "Testing 102", universityId = uni, academicYear = 2, credits = 4, department = "Computer Science" });
        updated.EnsureSuccessStatusCode();
        var row = Db(db => db.Courses.Single(c => c.Id == course.Id));
        Assert.Equal(("Testing 102", 2, 4, "Computer Science"), (row.Title, row.AcademicYear, row.Credits, row.Department));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/courses/{course.Id}")).StatusCode);
        Assert.False(Db(db => db.Courses.Any(c => c.Id == course.Id)));
    }

    [Fact]
    public async Task DeleteCourse_WithEnrolledStudents_IsRefusedAndKeepsGrades()
    {
        var courseId = Db(db => db.Enrollments.Select(e => e.CourseId).First());
        var before = Db(db => db.Enrollments.Count(e => e.CourseId == courseId));

        var response = await _factory.AdminClient.DeleteAsync($"/api/admin/courses/{courseId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(before, Db(db => db.Enrollments.Count(e => e.CourseId == courseId)));
    }

    [Fact]
    public async Task Notifications_ToChosenUsers_ArriveAndUnknownUserRejected()
    {
        var ids = Db(db => db.Users.Where(u => !u.IsDeleted).OrderBy(u => u.Id).Select(u => u.Id).Take(2).ToArray());
        var title = $"Check-in {Guid.NewGuid():N}";

        var response = await _factory.AdminClient.PostAsJsonAsync("/api/admin/notifications", new { title, body = "Hello", userIds = ids });

        response.EnsureSuccessStatusCode();
        Assert.Equal(2, Db(db => db.Notifications.Count(n => n.Title == title && ids.Contains(n.UserId))));
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.AdminClient.PostAsJsonAsync("/api/admin/notifications",
            new { title, body = "Hello", userIds = new[] { 999_999 } })).StatusCode);
    }

    [Fact]
    public async Task Announcement_PostThenDelete()
    {
        var admin = _factory.AdminClient;
        var title = $"Notice {Guid.NewGuid():N}";
        (await admin.PostAsJsonAsync("/api/admin/announcements", new { title, body = "Body", universityId = AnyUniversityId() })).EnsureSuccessStatusCode();
        var id = Db(db => db.Announcements.Single(a => a.Title == title).Id);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/announcements/{id}")).StatusCode);
        Assert.False(Db(db => db.Announcements.Any(a => a.Id == id)));
    }

    private record CourseRow(int Id, string Code, string Title);
}
