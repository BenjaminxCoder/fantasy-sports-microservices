using LeaderboardService.Models;
using Microsoft.EntityFrameworkCore;

namespace LeaderboardService.Data;

public class LeaderboardDbContext : DbContext
{
    public LeaderboardDbContext(
        DbContextOptions<LeaderboardDbContext> options)
        : base(options)
    {
    }

    public DbSet<LeaderboardSnapshot> Snapshots =>
        Set<LeaderboardSnapshot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var snapshot = modelBuilder.Entity<LeaderboardSnapshot>();

        // Keep leaderboard data in its own schema.
        snapshot.ToTable("LeaderboardSnapshots", "leaderboard");

        snapshot.HasKey(s => s.Id);

        snapshot.Property(s => s.TeamName)
            .HasMaxLength(200)
            .IsRequired();

        snapshot.Property(s => s.TotalPoints)
            .HasPrecision(18, 2);

        // Each refresh contains one result per team.
        snapshot.HasIndex(s => new { s.RefreshId, s.TeamId })
            .IsUnique();
    }
}
