// src/TeamChallengeHub.Api/Data/AppDbContext.cs
using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data.Entities;

namespace TeamChallengeHub.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Challenge> Challenges => Set<Challenge>();
    public DbSet<SolutionOption> Options => Set<SolutionOption>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Challenge>()
            .Property(c => c.Status)
            .HasConversion<string>();

        modelBuilder.Entity<SolutionOption>()
            .HasOne(o => o.Challenge)
            .WithMany(c => c.Options)
            .HasForeignKey(o => o.ChallengeId);

        modelBuilder.Entity<User>().HasData(
            new User { Id = 1, Name = "Alex Kim" },
            new User { Id = 2, Name = "Jordan Patel" },
            new User { Id = 3, Name = "Sam Rivera" },
            new User { Id = 4, Name = "Taylor Nguyen" },
            new User { Id = 5, Name = "Morgan Chen" }
        );
    }
}
