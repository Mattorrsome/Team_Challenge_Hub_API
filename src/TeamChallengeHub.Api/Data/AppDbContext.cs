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

        modelBuilder.Entity<User>()
            .Property(u => u.Role)
            .HasConversion<string>();

        modelBuilder.Entity<User>()
            .HasIndex(u => u.Username)
            .IsUnique();

        modelBuilder.Entity<User>().HasData(
            new User { Id = 1, Name = "Alex Kim", Username = "alex.kim", Role = UserRole.Admin },
            new User { Id = 2, Name = "Jordan Patel", Username = "jordan.patel", Role = UserRole.Collaborator },
            new User { Id = 3, Name = "Sam Rivera", Username = "sam.rivera", Role = UserRole.Collaborator },
            new User { Id = 4, Name = "Taylor Nguyen", Username = "taylor.nguyen", Role = UserRole.Collaborator },
            new User { Id = 5, Name = "Morgan Chen", Username = "morgan.chen", Role = UserRole.Collaborator }
        );
    }
}
