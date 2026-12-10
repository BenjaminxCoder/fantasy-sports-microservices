using System.Text.Json.Serialization;

namespace LeaderboardService.Models;

public class PlayerTotalDto
{
    [JsonPropertyName("playerID")]
    public int PlayerId { get; set; }

    public int CompetitionsPlayed { get; set; }

    public decimal TotalFantasyPoints { get; set; }
}
