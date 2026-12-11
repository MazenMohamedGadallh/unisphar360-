using Microsoft.EntityFrameworkCore;
using UniSphere.Api.Data;
using UniSphere.Api.Services;
using Xunit;

namespace UniSphere.Api.Tests;

// Outside Development the public demo passwords must never work.
public class DemoPasswordTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), "unisphere-demo-pw-" + Guid.NewGuid().ToString("N") + ".db");

    private AppDbContext NewDb()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_dbPath}").Options);
        db.Database.EnsureCreated();
        return db;
    }

    [Fact]
    public void Production_FreshAndExistingDatabases_DoNotKeepDemoPasswords()
    {
        const string adminPassword = "test-admin-password-123";
        Environment.SetEnvironmentVariable("UNISPHERE_ADMIN_PASSWORD", adminPassword);
        try
        {
            // An existing install seeded in Development still has the demo passwords ...
            using (var db = NewDb()) DbSeeder.Seed(db, isDevelopment: true);
            // ... and the first production start replaces them.
            using (var db = NewDb())
            {
                DbSeeder.Seed(db, isDevelopment: false);
                var admin = db.Users.Single(u => u.Email == "admin@unisphere.edu");
                Assert.False(PasswordService.Verify("Admin123!", admin.PasswordHash));
                Assert.True(PasswordService.Verify(adminPassword, admin.PasswordHash));
                var student = db.Users.Single(u => u.Email == "mazenmohamed@unisphere.edu");
                Assert.False(PasswordService.Verify("Password123!", student.PasswordHash));
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("UNISPHERE_ADMIN_PASSWORD", null);
        }
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(_dbPath); } catch { /* temp file */ }
    }
}
