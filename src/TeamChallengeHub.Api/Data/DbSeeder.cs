// src/TeamChallengeHub.Api/Data/DbSeeder.cs
using Microsoft.AspNetCore.Identity;
using TeamChallengeHub.Api.Data.Entities;

namespace TeamChallengeHub.Api.Data;

public static class DbSeeder
{
    /// <summary>
    /// Password given to the seeded demo users. Documented in
    /// docs/specs/2026-08-03-auth-roles-backend.md — rotate before any
    /// non-local deployment.
    /// </summary>
    public const string DefaultSeedPassword = "ChangeMe123!";

    /// <summary>
    /// Fills in a default password for any user row that has none (the seeded
    /// demo users, whose hash can't live in HasData because it is salted).
    /// Idempotent: users with a hash are left untouched.
    /// </summary>
    public static void EnsureSeededPasswords(AppDbContext db, IPasswordHasher<User> hasher)
    {
        var pending = db.Users.Where(u => u.PasswordHash == string.Empty).ToList();
        if (pending.Count == 0) return;

        foreach (var user in pending)
            user.PasswordHash = hasher.HashPassword(user, DefaultSeedPassword);

        db.SaveChanges();
    }
}
