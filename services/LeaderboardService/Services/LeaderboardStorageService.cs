using LeaderboardService.Data;
using LeaderboardService.Models;
using Microsoft.EntityFrameworkCore;

namespace LeaderboardService.Services;

public class LeaderboardStorageService
{
    private readonly LeaderboardDbContext _db;
    private readonly RankingService _rankingService;

    public LeaderboardStorageService(
        LeaderboardDbContext db,
        RankingService rankingService)
    {
        _db = db;
        _rankingService = rankingService;
    }

    public async Task<Guid> SaveAsync(
        List<LeaderboardEntry> teams,
        CancellationToken cancellationToken = default)
    {
        if (teams.Count == 0)
        {
            throw new ArgumentException("Please provide at least one team.");
        }

        if (teams.Select(t => t.TeamId).Distinct().Count() != teams.Count)
        {
            throw new ArgumentException("Each team must have a unique TeamId.");
        }

        if (teams.Any(t => t.TeamId <= 0 ||
            string.IsNullOrWhiteSpace(t.TeamName) ||
            t.TeamName.Length > 200))
        {
            throw new ArgumentException(
                "Each team needs a positive ID and a name of 1–200 characters.");
        }

        // Match the database's two decimal places before ranking.
        var normalized = teams.Select(t => new LeaderboardEntry
        {
            TeamId = t.TeamId,
            TeamName = t.TeamName.Trim(),
            TotalPoints = decimal.Round(
                t.TotalPoints, 2, MidpointRounding.AwayFromZero)
        });

        var ranked = _rankingService.RankTeams(normalized);
        var refreshId = Guid.NewGuid();
        var calculatedAt = DateTime.UtcNow;

        var snapshots = ranked.Select(team => new LeaderboardSnapshot
        {
            RefreshId = refreshId,
            TeamId = team.TeamId,
            TeamName = team.TeamName,
            TotalPoints = team.TotalPoints,
            Rank = team.Rank,
            CalculatedAtUtc = calculatedAt
        }).ToList();

        // Save this entire refresh together.
        _db.Snapshots.AddRange(snapshots);
        await _db.SaveChangesAsync(cancellationToken);

        return refreshId;
    }

    public async Task<List<LeaderboardSnapshot>> GetLatestAsync(
        CancellationToken cancellationToken = default)
    {
        var refreshId = await _db.Snapshots
            .AsNoTracking()
            .OrderByDescending(s => s.CalculatedAtUtc)
            .ThenByDescending(s => s.Id)
            .Select(s => (Guid?)s.RefreshId)
            .FirstOrDefaultAsync(cancellationToken);

        if (refreshId is null)
        {
            return new List<LeaderboardSnapshot>();
        }

        // Read only the teams belonging to the latest saved refresh.
        return await _db.Snapshots
            .AsNoTracking()
            .Where(s => s.RefreshId == refreshId.Value)
            .OrderBy(s => s.Rank)
            .ThenBy(s => s.TeamId)
            .ToListAsync(cancellationToken);
    }
}