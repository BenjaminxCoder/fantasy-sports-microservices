namespace PerformanceTrackingService;

// ---- Requests ----

/// <summary>Body for POST /api/competitions/simulate. Both fields are optional.</summary>
public sealed record SimulateRequest(string? Name, List<int>? PlayerIDs);

/// <summary>Body for PUT /api/stats/{statID}. Send all seven fields; fantasy points are recalculated from them.</summary>
public sealed record UpdateStatRequest(
    int Points,
    int Rebounds,
    int Assists,
    int Steals,
    int Blocks,
    int Turnovers,
    int MinutesPlayed);

// ---- Responses ----

public sealed record Competition(int CompetitionID, string Name, DateTime SimulatedAt, int PlayerCount);

public sealed record PlayerStat(
    int StatID,
    int CompetitionID,
    int PlayerID,
    int Points,
    int Rebounds,
    int Assists,
    int Steals,
    int Blocks,
    int Turnovers,
    int MinutesPlayed,
    decimal FantasyPoints,
    DateTime RecordedAt);

public sealed record CompetitionDetail(Competition Competition, IReadOnlyList<PlayerStat> Stats);

public sealed record PlayerTotal(int PlayerID, int CompetitionsPlayed, decimal TotalFantasyPoints);

public sealed record NotificationResult(bool Notified, string Message);

public sealed record SimulationResult(
    Competition Competition,
    IReadOnlyList<PlayerStat> Stats,
    string PlayerSource,
    NotificationResult Leaderboard);

// ---- Internal ----

/// <summary>A player from the Player Management Service (players.Players). Position is null when IDs come from the request body.</summary>
public sealed record PlayerInfo(int PlayerID, string? Position);

/// <summary>A generated box-score line that has not been saved yet.</summary>
public sealed record NewStat(
    int PlayerID,
    int Points,
    int Rebounds,
    int Assists,
    int Steals,
    int Blocks,
    int Turnovers,
    int MinutesPlayed,
    decimal FantasyPoints);

/// <summary>Payload sent to the Leaderboard Service when stats change.</summary>
public sealed record StatsUpdatedEvent(int CompetitionID, List<int> PlayerIDs, DateTime OccurredAt);

/// <summary>Thrown when another service can't be reached or isn't configured.</summary>
public sealed class DependencyUnavailableException(string message) : Exception(message);

/// <summary>Thrown when the PerformanceDb connection string is missing.</summary>
public sealed class DatabaseNotConfiguredException(string message) : Exception(message);

/// <summary>
/// Makes up a basketball box score for each player and turns it into fantasy points.
/// Uses the player's Position (from players.Players) so guards get more assists and centers more rebounds and blocks.
/// </summary>
public static class StatGenerator
{
    // Fantasy scoring weights (common fantasy basketball scoring). Change them here if your team agrees on others.
    public const decimal PerPoint = 1.0m;
    public const decimal PerRebound = 1.2m;
    public const decimal PerAssist = 1.5m;
    public const decimal PerSteal = 3.0m;
    public const decimal PerBlock = 3.0m;
    public const decimal PerTurnover = -1.0m;

    // Per-36-minute ranges (min, max) by position.
    private sealed record Profile(
        (int Min, int Max) Points,
        (int Min, int Max) Rebounds,
        (int Min, int Max) Assists,
        (int Min, int Max) Steals,
        (int Min, int Max) Blocks,
        (int Min, int Max) Turnovers);

    private static readonly Profile Guard = new((12, 30), (2, 6), (4, 10), (0, 3), (0, 1), (1, 4));
    private static readonly Profile Forward = new((10, 26), (4, 9), (2, 5), (0, 2), (0, 2), (1, 3));
    private static readonly Profile Center = new((8, 22), (8, 14), (1, 3), (0, 2), (1, 4), (1, 3));
    private static readonly Profile Unknown = new((8, 26), (3, 9), (2, 6), (0, 2), (0, 2), (1, 3));

    public static NewStat Generate(PlayerInfo player)
    {
        var rng = Random.Shared;

        // About 1 in 10 players sits out; everyone else plays 12-40 minutes.
        int minutes = rng.Next(10) == 0 ? 0 : rng.Next(12, 41);
        var profile = ProfileFor(player.Position);

        int Roll((int Min, int Max) range) =>
            (int)Math.Round(rng.Next(range.Min, range.Max + 1) * minutes / 36.0, MidpointRounding.AwayFromZero);

        int points = Roll(profile.Points);
        int rebounds = Roll(profile.Rebounds);
        int assists = Roll(profile.Assists);
        int steals = Roll(profile.Steals);
        int blocks = Roll(profile.Blocks);
        int turnovers = Roll(profile.Turnovers);

        return new NewStat(player.PlayerID, points, rebounds, assists, steals, blocks, turnovers, minutes,
            CalculateFantasyPoints(points, rebounds, assists, steals, blocks, turnovers));
    }

    private static Profile ProfileFor(string? position)
    {
        var pos = position?.Trim().ToLowerInvariant() ?? "";
        if (pos.Contains("guard") || pos is "pg" or "sg" or "g") return Guard;
        if (pos.Contains("center") || pos.Contains("centre") || pos is "c") return Center;
        if (pos.Contains("forward") || pos is "sf" or "pf" or "f") return Forward;
        return Unknown;
    }

    public static decimal CalculateFantasyPoints(int points, int rebounds, int assists, int steals, int blocks, int turnovers) =>
        points * PerPoint
        + rebounds * PerRebound
        + assists * PerAssist
        + steals * PerSteal
        + blocks * PerBlock
        + turnovers * PerTurnover;

    /// <summary>Returns an error message, or null if the values are valid.</summary>
    public static string? Validate(UpdateStatRequest s)
    {
        if (s.Points is < 0 or > 100) return "points must be between 0 and 100.";
        if (s.Rebounds is < 0 or > 50) return "rebounds must be between 0 and 50.";
        if (s.Assists is < 0 or > 40) return "assists must be between 0 and 40.";
        if (s.Steals is < 0 or > 20) return "steals must be between 0 and 20.";
        if (s.Blocks is < 0 or > 20) return "blocks must be between 0 and 20.";
        if (s.Turnovers is < 0 or > 20) return "turnovers must be between 0 and 20.";
        if (s.MinutesPlayed is < 0 or > 70) return "minutesPlayed must be between 0 and 70.";
        return null;
    }
}