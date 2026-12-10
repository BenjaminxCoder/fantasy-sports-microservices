using LeaderboardService.Models;

namespace LeaderboardService.Services;

public class LeaderboardRefreshService
{
    private readonly TeamApiClient _teams;
    private readonly PlayerApiClient _players;
    private readonly PerformanceApiClient _performance;
    private readonly LeaderboardStorageService _storage;

    public LeaderboardRefreshService(
        TeamApiClient teams,
        PlayerApiClient players,
        PerformanceApiClient performance,
        LeaderboardStorageService storage)
    {
        _teams = teams;
        _players = players;
        _performance = performance;
        _storage = storage;
    }

    public async Task<Guid> RefreshAsync(
        CancellationToken cancellationToken = default)
    {
        var teams = await _teams.GetTeamsAsync(cancellationToken);
        var players = await _players.GetPlayersAsync(cancellationToken);

        if (teams.Count == 0)
        {
            throw new InvalidOperationException(
                "No teams are available to rank.");
        }

        var teamIds = teams.Select(t => t.TeamId).ToHashSet();

        var draftedPlayers = players
            .Where(p => p.IsDrafted && p.TeamId.HasValue)
            .ToList();

        if (draftedPlayers.Any(p => !teamIds.Contains(p.TeamId!.Value)))
        {
            throw new InvalidOperationException(
                "A drafted player references an unknown team.");
        }

        if (draftedPlayers.Select(p => p.PlayerId).Distinct().Count()
            != draftedPlayers.Count)
        {
            throw new InvalidOperationException(
                "The Player Service returned duplicate player IDs.");
        }

        var totals = await _performance.GetTotalsAsync(
            draftedPlayers.Select(p => p.PlayerId),
            cancellationToken);

        if (totals.Select(t => t.PlayerId).Distinct().Count() != totals.Count)
        {
            throw new InvalidOperationException(
                "The Performance Service returned duplicate player totals.");
        }

        var pointsByPlayer = totals.ToDictionary(
            t => t.PlayerId,
            t => t.TotalFantasyPoints);

        // Require totals for every drafted player to avoid saving partial scores.
        if (draftedPlayers.Any(p => !pointsByPlayer.ContainsKey(p.PlayerId)))
        {
            throw new InvalidOperationException(
                "Performance totals are missing for one or more drafted players.");
        }

        var pointsByTeam = draftedPlayers
            .GroupBy(p => p.TeamId!.Value)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(p => pointsByPlayer[p.PlayerId]));

        // Teams without drafted players receive zero points.
        var entries = teams.Select(team => new LeaderboardEntry
        {
            TeamId = team.TeamId,
            TeamName = team.Name,
            TotalPoints = pointsByTeam.GetValueOrDefault(team.TeamId)
        }).ToList();

        // Save only after every API request and validation succeeds.
        return await _storage.SaveAsync(entries, cancellationToken);
    }
}
