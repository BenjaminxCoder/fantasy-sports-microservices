using LeaderboardService.Models;

namespace LeaderboardService.Services;

public class RankingService
{
    public List<LeaderboardEntry> RankTeams(
        IEnumerable<LeaderboardEntry> teams)
    {
        var ranked = teams
            .OrderByDescending(t => t.TotalPoints)
            .ThenBy(t => t.TeamId)
            .Select(t => new LeaderboardEntry
            {
                TeamId = t.TeamId,
                TeamName = t.TeamName,
                TotalPoints = t.TotalPoints
            })
            .ToList();

        for (int i = 0; i < ranked.Count; i++)
        {
            ranked[i].Rank =
                i > 0 && ranked[i].TotalPoints == ranked[i - 1].TotalPoints
                    ? ranked[i - 1].Rank
                    : i + 1;
        }

        return ranked;
    }
}