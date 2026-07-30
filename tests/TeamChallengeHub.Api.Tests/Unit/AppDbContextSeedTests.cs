// tests/TeamChallengeHub.Api.Tests/Unit/AppDbContextSeedTests.cs
using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class AppDbContextSeedTests
{
    [Fact]
    public void Migrating_seeds_five_users()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"seed-test-{Guid.NewGuid()}.db");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        try
        {
            using var context = new AppDbContext(options);
            context.Database.Migrate();

            Assert.Equal(5, context.Users.Count());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }
}
