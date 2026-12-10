namespace LeaderboardService.Models;

// Team information received from the Team Service API.
public class TeamDto
{
    public int TeamId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}