using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using UniSphere.Api.Data;
using UniSphere.Api.Dtos;
using UniSphere.Api.Models;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

public class AccountSetupTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public AccountSetupTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task GoogleSignUp_PicksDoctorRole_ThenRequestsCourses_AndAdminApproves()
    {
        var (client, universityId, courseIds) = await NewAccountWithoutUniversityAsync();
        Assert.Equal("/welcome", (await client.GetFromJsonAsync<SetupStatusDto>("/api/auth/setup-status"))!.NextStep);

        var bad = await client.PostAsJsonAsync("/api/auth/complete-signup",
            new CompleteSignupRequest("Doctor", universityId, null, "", "", null, null));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode); // specialization missing

        var ok = await client.PostAsJsonAsync("/api/auth/complete-signup",
            new CompleteSignupRequest("Doctor", universityId, null, "", "Artificial Intelligence", null, null));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var pending = _factory.AuthedClient((await ok.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        Assert.Equal("/doctor/pending", (await pending.GetFromJsonAsync<SetupStatusDto>("/api/auth/setup-status"))!.NextStep);
        // Not confirmed yet: every doctor endpoint is closed.
        Assert.Equal(HttpStatusCode.Forbidden, (await pending.GetAsync("/api/doctor/course-requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await pending.GetAsync("/api/doctor/dashboard")).StatusCode);

        var doctor = await ConfirmAsync(pending);
        Assert.Equal("/doctor/onboarding", (await doctor.GetFromJsonAsync<SetupStatusDto>("/api/auth/setup-status"))!.NextStep);

        // The role can't be changed again once the university is set.
        var again = await doctor.PostAsJsonAsync("/api/auth/complete-signup",
            new CompleteSignupRequest("Student", universityId, 2, "Engineering", null, null, null));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);

        var options = await doctor.GetFromJsonAsync<List<DoctorCourseOptionDto>>("/api/doctor/course-requests");
        Assert.Equal(courseIds.OrderBy(x => x), options!.Select(o => o.CourseId).OrderBy(x => x));
        var send = await doctor.PostAsJsonAsync("/api/doctor/course-requests", new CreateCourseRequestsRequest(new[] { courseIds[0], courseIds[1] }));
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);
        Assert.Null((await doctor.GetFromJsonAsync<SetupStatusDto>("/api/auth/setup-status"))!.NextStep);

        var admin = _factory.AdminClient;
        var waiting = (await admin.GetFromJsonAsync<List<CourseRequestDto>>("/api/course-assignments/requests"))!
            .Where(r => courseIds.Contains(r.CourseId)).ToList();
        Assert.Equal(2, waiting.Count);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/course-assignments/requests/{waiting[0].Id}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/course-assignments/requests/{waiting[1].Id}/reject", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/course-assignments/requests/{waiting[1].Id}/approve", null)).StatusCode);

        var after = (await doctor.GetFromJsonAsync<List<DoctorCourseOptionDto>>("/api/doctor/course-requests"))!.ToDictionary(o => o.CourseId, o => o.Status);
        Assert.Equal("Teaching", after[waiting[0].CourseId]);
        Assert.Equal("Rejected", after[waiting[1].CourseId]);
    }

    [Fact]
    public async Task CourseRequests_OnlyAcceptCoursesOfTheDoctorsUniversity()
    {
        var (client, universityId, _) = await NewAccountWithoutUniversityAsync();
        var (_, _, otherCourses) = await NewAccountWithoutUniversityAsync();
        var ok = await client.PostAsJsonAsync("/api/auth/complete-signup",
            new CompleteSignupRequest("Doctor", universityId, null, "", "Networks", null, null));
        var doctor = await ConfirmAsync(_factory.AuthedClient((await ok.Content.ReadFromJsonAsync<AuthResponse>())!.Token));
        var send = await doctor.PostAsJsonAsync("/api/doctor/course-requests", new CreateCourseRequestsRequest(otherCourses));
        Assert.Equal(HttpStatusCode.BadRequest, send.StatusCode);
    }

    [Fact]
    public async Task GoogleSignUp_AsStudent_GoesToStudentOnboarding()
    {
        var (client, universityId, _) = await NewAccountWithoutUniversityAsync();
        var ok = await client.PostAsJsonAsync("/api/auth/complete-signup",
            new CompleteSignupRequest("Student", universityId, 2, "Computer Science", null, null, null));
        var student = _factory.AuthedClient((await ok.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        Assert.Equal("/student/onboarding", (await student.GetFromJsonAsync<SetupStatusDto>("/api/auth/setup-status"))!.NextStep);
        Assert.Equal(3, (await student.GetFromJsonAsync<List<StudentCatalogCourseDto>>("/api/student/profile/catalog"))!.Count);
    }

    [Fact]
    public async Task DemoAccounts_HaveNoSetupLeft()
    {
        foreach (var client in new[] { _factory.StudentClient, _factory.DoctorClient, _factory.GraduateClient, _factory.AdminClient })
            Assert.Null((await client.GetFromJsonAsync<SetupStatusDto>("/api/auth/setup-status"))!.NextStep);
    }

    [Fact]
    public async Task StudentWhoSignedUpAsDoctor_AdminSendsThemBackToPickAgain()
    {
        var (client, universityId, _) = await NewAccountWithoutUniversityAsync();
        var ok = await client.PostAsJsonAsync("/api/auth/complete-signup",
            new CompleteSignupRequest("Doctor", universityId, null, "", "Physics", null, null));
        var fake = _factory.AuthedClient((await ok.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        var id = (await fake.GetFromJsonAsync<AuthUserDto>("/api/auth/me"))!.Id;

        var admin = _factory.AdminClient;
        Assert.Contains((await admin.GetFromJsonAsync<List<PendingDoctorDto>>("/api/admin/doctor-verifications"))!, d => d.Id == id);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/admin/doctor-verifications/{id}/decline", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/admin/doctor-verifications/{id}/confirm", null)).StatusCode);

        // Back to the first step, where they can now pick Student.
        Assert.Equal("/welcome", (await fake.GetFromJsonAsync<SetupStatusDto>("/api/auth/setup-status"))!.NextStep);
        var asStudent = await fake.PostAsJsonAsync("/api/auth/complete-signup",
            new CompleteSignupRequest("Student", universityId, 1, "Computer Science", null, null, null));
        Assert.Equal(HttpStatusCode.OK, asStudent.StatusCode);
        Assert.Equal("Student", (await asStudent.Content.ReadFromJsonAsync<AuthResponse>())!.User.Role);
    }

    [Fact]
    public async Task RegisterFormDoctor_WaitsForConfirmation()
    {
        var email = $"newdoc.{Guid.NewGuid():N}@unisphere.edu";
        var resp = await _factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            firstName = "New", lastName = "Doctor", phoneNumber = "01012345678", email, gender = "Male", age = 40,
            role = "Doctor", password = "Doctor@1234", confirmPassword = "Doctor@1234", specialization = "Networks", universityId = 1
        });
        Assert.True(resp.IsSuccessStatusCode, await resp.Content.ReadAsStringAsync());
        var client = _factory.AuthedClient((await resp.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
        Assert.Equal("/doctor/pending", (await client.GetFromJsonAsync<SetupStatusDto>("/api/auth/setup-status"))!.NextStep);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/doctor/dashboard")).StatusCode);
    }

    // The admin confirms the doctor; a refreshed token then carries the Doctor role.
    private async Task<HttpClient> ConfirmAsync(HttpClient pending)
    {
        var id = (await pending.GetFromJsonAsync<AuthUserDto>("/api/auth/me"))!.Id;
        Assert.Equal(HttpStatusCode.NoContent, (await _factory.AdminClient.PostAsync($"/api/admin/doctor-verifications/{id}/confirm", null)).StatusCode);
        var refreshed = await pending.PostAsync("/api/auth/refresh", null);
        return _factory.AuthedClient((await refreshed.Content.ReadFromJsonAsync<AuthResponse>())!.Token);
    }

    // Like a fresh Google sign-up: a student with no university, plus a university with three courses.
    private async Task<(HttpClient Client, int UniversityId, int[] Courses)> NewAccountWithoutUniversityAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var uni = new University { Name = $"Setup U {Guid.NewGuid():N}" };
        db.Universities.Add(uni);
        await db.SaveChangesAsync();
        var courses = Enumerable.Range(1, 3)
            .Select(i => new Course { Code = $"SET{i}{Random.Shared.Next(100, 999)}", Title = $"Setup course {i}", UniversityId = uni.Id })
            .ToList();
        db.Courses.AddRange(courses);
        var email = $"setup.{Guid.NewGuid():N}@gmail.com";
        db.Users.Add(new User
        {
            FirstName = "New", LastName = "Person", FullName = "New Person", Email = email, Major = "Undeclared",
            Role = UserRole.Student, PasswordHash = PasswordService.Hash("Setup123!"),
        });
        await db.SaveChangesAsync();
        var client = _factory.AuthedClient(await _factory.LoginAsync(email, "Setup123!"));
        return (client, uni.Id, courses.Select(c => c.Id).ToArray());
    }
}
