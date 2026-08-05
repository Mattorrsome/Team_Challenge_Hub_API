using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Data.Entities;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class DbSeederTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _hasher = new PasswordHasher<User>();

    public DbSeederTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection).Options);
        // EnsureCreated applies the model's HasData seed rows without migrations.
        _db.Database.EnsureCreated();
    }

    [Fact]
    public void Seeded_users_have_usernames_and_exactly_one_admin()
    {
        var users = _db.Users.OrderBy(u => u.Id).ToList();

        Assert.Equal(5, users.Count);
        Assert.Equal(
            new[] { "alex.kim", "jordan.patel", "sam.rivera", "taylor.nguyen", "morgan.chen" },
            users.Select(u => u.Username));
        Assert.Single(users, u => u.Role == UserRole.Admin);
        Assert.Equal("alex.kim", users.Single(u => u.Role == UserRole.Admin).Username);
    }

    [Fact]
    public void EnsureSeededPasswords_sets_a_verifiable_default_password()
    {
        DbSeeder.EnsureSeededPasswords(_db, _hasher);

        var admin = _db.Users.Single(u => u.Username == "alex.kim");
        Assert.NotEqual(string.Empty, admin.PasswordHash);
        Assert.Equal(
            PasswordVerificationResult.Success,
            _hasher.VerifyHashedPassword(admin, admin.PasswordHash, DbSeeder.DefaultSeedPassword));
    }

    [Fact]
    public void EnsureSeededPasswords_does_not_rehash_an_existing_password()
    {
        DbSeeder.EnsureSeededPasswords(_db, _hasher);
        var firstHash = _db.Users.Single(u => u.Username == "alex.kim").PasswordHash;

        DbSeeder.EnsureSeededPasswords(_db, _hasher);

        Assert.Equal(firstHash, _db.Users.Single(u => u.Username == "alex.kim").PasswordHash);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
