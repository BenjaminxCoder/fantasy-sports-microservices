using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PerformanceTrackingService;


// requires an X-Api-Key header on every /api request. /health and / stay open so Azure and testers can ping the service.
// the expected key comes from the "ApiKey" setting (App Service environment variable in Azure).
public sealed class ApiKeyMiddleware(RequestDelegate next, IConfiguration config, ILogger<ApiKeyMiddleware> logger)
{
    public const string HeaderName = "X-Api-Key";

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var expected = config["ApiKey"];
        if (string.IsNullOrWhiteSpace(expected))
        {
            logger.LogError("The ApiKey setting is empty, so all /api requests are being refused");
            await Results.Problem(
                title: "Server misconfigured",
                detail: "The ApiKey setting is not configured on this service.",
                statusCode: StatusCodes.Status500InternalServerError).ExecuteAsync(context);
            return;
        }

        var provided = context.Request.Headers[HeaderName].ToString();
        if (!KeysMatch(provided, expected))
        {
            await Results.Problem(
                title: "Unauthorized",
                detail: $"Missing or invalid {HeaderName} header.",
                statusCode: StatusCodes.Status401Unauthorized).ExecuteAsync(context);
            return;
        }

        await next(context);
    }

    // Constant-time comparison so the key can't be guessed from response timing.
    private static bool KeysMatch(string provided, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(expected));
}

internal static class OutboundAuth
{
    /// <summary>
    /// Adds the API key the other services expect. Uses Services:ApiKey if set,
    /// otherwise this service's own ApiKey (for teams that share one key).
    /// </summary>
    public static void AddApiKey(HttpRequestMessage request, IConfiguration config)
    {
        var key = config["Services:ApiKey"];
        if (string.IsNullOrWhiteSpace(key)) key = config["ApiKey"];
        if (!string.IsNullOrWhiteSpace(key))
            request.Headers.Add(ApiKeyMiddleware.HeaderName, key);
    }
}

/// <summary>Calls the Player Management Service to get the players (PlayerID and Position) to simulate.</summary>
public sealed class PlayerServiceClient(HttpClient http, IConfiguration config, ILogger<PlayerServiceClient> logger)
{
    public async Task<List<PlayerInfo>> GetPlayersAsync(CancellationToken ct)
    {
        var baseUrl = config["Services:PlayerServiceUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new DependencyUnavailableException("The Player Management Service URL (Services:PlayerServiceUrl) is not configured.");

        var url = $"{baseUrl.TrimEnd('/')}/api/players";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            OutboundAuth.AddApiKey(request, config);

            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                throw new DependencyUnavailableException($"The Player Management Service returned HTTP {(int)response.StatusCode} for GET {url}.");

            await using var body = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(body, cancellationToken: ct);
            return ExtractPlayers(doc.RootElement);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
                                   || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Could not get players from {Url}", url);
            var reason = ex is TaskCanceledException ? "timed out" : ex.Message;
            throw new DependencyUnavailableException($"Could not get players from the Player Management Service ({reason}).");
        }
    }

    /// <summary>
    /// Reads the players list however the Player service shapes it:
    /// [ {"playerID": 1, "position": "Point Guard", ...} ] (any capitalization, or "id"),
    /// [1, 2, 3], or a wrapper like { "players": [ ... ] }.
    /// </summary>
    public static List<PlayerInfo> ExtractPlayers(JsonElement root)
    {
        var array = root;
        if (root.ValueKind == JsonValueKind.Object)
        {
            array = root.EnumerateObject()
                .Select(p => p.Value)
                .FirstOrDefault(v => v.ValueKind == JsonValueKind.Array);
        }
        if (array.ValueKind != JsonValueKind.Array)
            throw new JsonException("Expected a JSON array of players.");

        var players = new List<PlayerInfo>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var bareId))
                players.Add(new PlayerInfo(bareId, null));
            else if (item.ValueKind == JsonValueKind.Object && (TryGetInt(item, "playerID", out var id) || TryGetInt(item, "id", out id)))
                players.Add(new PlayerInfo(id, TryGetString(item, "position")));
        }
        return players.Where(p => p.PlayerID > 0).DistinctBy(p => p.PlayerID).ToList();
    }

    private static bool TryGetInt(JsonElement obj, string name, out int value)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase)
                && prop.Value.ValueKind == JsonValueKind.Number
                && prop.Value.TryGetInt32(out value))
                return true;
        }
        value = 0;
        return false;
    }

    private static string? TryGetString(JsonElement obj, string name)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.String)
                return prop.Value.GetString();
        }
        return null;
    }
}

/// <summary>
/// Tells the Leaderboard Service that stats changed. Failures are logged and reported in the response,
/// but never undo the saved stats: the leaderboard can always recalculate later.
/// </summary>
public sealed class LeaderboardClient(HttpClient http, IConfiguration config, ILogger<LeaderboardClient> logger)
{
    public async Task<NotificationResult> NotifyStatsUpdatedAsync(int competitionID, IEnumerable<int> playerIDs, CancellationToken ct)
    {
        var baseUrl = config["Services:LeaderboardServiceUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            return new NotificationResult(false, "Leaderboard URL (Services:LeaderboardServiceUrl) is not configured; notification skipped.");

        var url = $"{baseUrl.TrimEnd('/')}/api/leaderboard/refresh";
        try
        {
            // StringContent sends a Content-Length header (JsonContent would stream it chunked),
            // which works with every web framework your teammates might use.
            var payload = JsonSerializer.Serialize(
                new StatsUpdatedEvent(competitionID, playerIDs.ToList(), DateTime.UtcNow), JsonSerializerOptions.Web);
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            OutboundAuth.AddApiKey(request, config);

            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return new NotificationResult(true, $"Leaderboard notified (HTTP {(int)response.StatusCode}).");

            logger.LogWarning("Leaderboard returned HTTP {Status} for POST {Url}", (int)response.StatusCode, url);
            return new NotificationResult(false, $"Leaderboard returned HTTP {(int)response.StatusCode}; stats were still saved.");
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Could not notify the leaderboard at {Url}", url);
            var reason = ex is TaskCanceledException ? "timed out" : "unreachable";
            return new NotificationResult(false, $"Leaderboard {reason}; stats were still saved.");
        }
    }
}