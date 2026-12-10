namespace LeaderboardService.Models;

public class LeaderboardEntry
{
    public int Rank { get; set; }
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public decimal TotalPoints { get; set; }
}
