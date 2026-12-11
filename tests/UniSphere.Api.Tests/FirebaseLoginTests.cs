using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UniSphere.Api.Data;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

// /api/auth/firebase with a fake verifier: the token text is a key into a table of identities.
public class FirebaseLoginTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public FirebaseLoginTests(ApiFactory factory) => _factory = factory;

    private sealed class FakeVerifier(Dictionary<string, FirebaseIdentity> ids) : IFirebaseTokenVerifier
    {
        public bool IsConfigured => true;
        public Task<FirebaseIdentity?> VerifyAsync(string idToken) => Task.FromResult(ids.GetValueOrDefault(idToken));
    }

    private HttpClient ClientWith(Dictionary<string, FirebaseIdentity> ids) =>
        _factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddSingleton<IFirebaseTokenVerifier>(new FakeVerifier(ids)))).CreateClient();

    private static async Task<string> RoleOf(HttpResponseMessage r) =>
        (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("user").GetProperty("role").GetString()!;

    [Fact]
    public async Task NewEmail_CreatesStudentAccount_ThenSignsInAgainAsSameUser()
    {
        var email = $"social-{Guid.NewGuid():N}@gmail.com";
        var client = ClientWith(new() { ["t"] = new("uid1", email, true, "Laila Samir Fawzy", "google.com") });

        var first = await client.PostAsJsonAsync("/api/auth/firebase", new { idToken = "t" });
        var second = await client.PostAsJsonAsync("/api/auth/firebase", new { idToken = "t" });

        first.EnsureSuccessStatusCode();
        second.EnsureSuccessStatusCode();
        Assert.Equal("Student", await RoleOf(first));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = await db.Users.Where(u => u.Email == email).ToListAsync();
        Assert.Single(users);
        Assert.Equal(("Laila", "Samir Fawzy"), (users[0].FirstName, users[0].LastName));
    }

    [Fact]
    public async Task ExistingAccount_VerifiedEmail_SignsInAsThatAccount()
    {
        var client = ClientWith(new() { ["t"] = new("uid2", "Doctor@UniSphere.edu", true, "Dr X", "google.com") });

        var response = await client.PostAsJsonAsync("/api/auth/firebase", new { idToken = "t" });

        response.EnsureSuccessStatusCode();
        Assert.Equal("Doctor", await RoleOf(response));
    }

    [Fact]
    public async Task ExistingAccount_UnverifiedEmail_IsRefused()
    {
        // e.g. a GitHub account that lists someone else's address without proving it.
        var client = ClientWith(new() { ["t"] = new("uid3", "admin@unisphere.edu", false, "Not Admin", "github.com") });

        var response = await client.PostAsJsonAsync("/api/auth/firebase", new { idToken = "t" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task BadToken_Unauthorized_AndNoEmail_BadRequest()
    {
        var client = ClientWith(new() { ["no-email"] = new("uid4", null, false, "Anon", "facebook.com") });

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/firebase", new { idToken = "forged" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/firebase", new { idToken = "no-email" })).StatusCode);
    }
}
