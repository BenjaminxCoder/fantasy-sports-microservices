namespace LeaderboardService.Models;

// Stores a team's score from a leaderboard refresh.
public class LeaderboardSnapshot
{
    public int Id { get; set; }
    public Guid RefreshId { get; set; }
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public decimal TotalPoints { get; set; }
    public int Rank { get; set; }
    public DateTime CalculatedAtUtc { get; set; }
}