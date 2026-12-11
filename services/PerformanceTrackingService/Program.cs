using Microsoft.OpenApi;
using PerformanceTrackingService;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DatabaseExceptionHandler>();

builder.Services.AddSingleton<IDbConnectionFactory, SqlConnectionFactory>();
builder.Services.AddSingleton<IStatsRepository, StatsRepository>();

// Short timeouts so a slow or dead service doesn't hang this one.
builder.Services.AddHttpClient<PlayerServiceClient>(c => c.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddHttpClient<LeaderboardClient>(c => c.Timeout = TimeSpan.FromSeconds(5));

// Swagger: describes every endpoint and adds an "Authorize" button for the X-Api-Key header.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Performance Tracking Service",
        Version = "v1",
        Description = "Simulates basketball games and tracks player stats. Click Authorize and enter the API key before calling /api endpoints."
    });

    options.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Name = ApiKeyMiddleware.HeaderName,
        Description = "On your PC the key is local-dev-key."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("ApiKey", document)] = []
    });
});

//cors
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();

// Swagger UI only runs on your PC (Development), not on Azure.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.EnablePersistAuthorization());
}

app.UseMiddleware<ApiKeyMiddleware>();

// ---------- Open endpoints (no API key) ----------

app.MapGet("/", () => Results.Ok(new
{
    service = "Performance Tracking Service",
    health = "/health",
    swagger = "/swagger (on your PC only)",
    endpoints = new[]
    {
        "POST /api/competitions/simulate",
        "GET  /api/competitions",
        "GET  /api/competitions/{competitionID}",
        "GET  /api/stats/players/{playerID}",
        "GET  /api/stats/totals?playerIDs=1,2,3",
        "PUT  /api/stats/{statID}"
    },
    auth = $"Send the {ApiKeyMiddleware.HeaderName} header on /api requests."
}))
.ExcludeFromDescription();

app.MapGet("/health", async (IStatsRepository repo, CancellationToken ct) =>
{
    var dbOk = await repo.CanConnectAsync(ct);
    return Results.Ok(new
    {
        service = "performance-tracking",
        status = "up",
        database = dbOk ? "reachable" : "unreachable",
        timeUtc = DateTime.UtcNow
    });
})
.WithTags("Health")
.WithSummary("Is the service up, and can it reach the database? (No key needed.)");

// ---------- API (X-Api-Key required) ----------

var api = app.MapGroup("/api");

// Simulate a game: get players, generate a box score for each, save them, tell the leaderboard.
api.MapPost("/competitions/simulate", async (
    SimulateRequest? body,
    PlayerServiceClient players,
    LeaderboardClient leaderboard,
    IStatsRepository repo,
    CancellationToken ct) =>
{
    List<PlayerInfo> roster;
    string playerSource;

    if (body?.PlayerIDs is { Count: > 0 } given)
    {
        // Lets you test this service on its own, without the Player Management Service.
        roster = given.Where(id => id > 0).Distinct().Select(id => new PlayerInfo(id, null)).ToList();
        playerSource = "request body";
    }
    else
    {
        try
        {
            roster = await players.GetPlayersAsync(ct);
            playerSource = "Player Management Service";
        }
        catch (DependencyUnavailableException ex)
        {
            return Results.Problem(
                title: "Player Management Service unavailable",
                detail: ex.Message + " To simulate anyway, send the player IDs in the body, e.g. { \"playerIDs\": [1, 2, 3] }.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    if (roster.Count == 0)
        return Results.Problem(title: "No players", detail: "There are no players to simulate.", statusCode: StatusCodes.Status400BadRequest);
    if (roster.Count > 500)
        return Results.Problem(title: "Too many players", detail: "A competition can have at most 500 players.", statusCode: StatusCodes.Status400BadRequest);

    var name = string.IsNullOrWhiteSpace(body?.Name) ? $"Game {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC" : body.Name.Trim();
    if (name.Length > 100)
        return Results.Problem(title: "Name too long", detail: "name must be 100 characters or fewer.", statusCode: StatusCodes.Status400BadRequest);

    var generated = roster.Select(StatGenerator.Generate).ToList();
    var saved = await repo.SaveCompetitionAsync(name, generated, ct);

    var notification = await leaderboard.NotifyStatsUpdatedAsync(
        saved.Competition.CompetitionID, roster.Select(p => p.PlayerID), ct);

    return Results.Created(
        $"/api/competitions/{saved.Competition.CompetitionID}",
        new SimulationResult(saved.Competition, saved.Stats, playerSource, notification));
})
.WithTags("Games")
.WithSummary("Simulate a game. Leave playerIDs out to get the players from the Player Management Service.")
.Produces<SimulationResult>(StatusCodes.Status201Created)
.ProducesProblem(StatusCodes.Status400BadRequest)
.ProducesProblem(StatusCodes.Status503ServiceUnavailable);

api.MapGet("/competitions", async (IStatsRepository repo, CancellationToken ct) =>
    Results.Ok(await repo.GetCompetitionsAsync(ct)))
.WithTags("Games")
.WithSummary("List every simulated game, newest first.")
.Produces<List<Competition>>();

api.MapGet("/competitions/{competitionID:int}", async (int competitionID, IStatsRepository repo, CancellationToken ct) =>
    await repo.GetCompetitionAsync(competitionID, ct) is { } detail
        ? Results.Ok(detail)
        : Results.Problem(title: "Not found", detail: $"Competition {competitionID} does not exist.", statusCode: StatusCodes.Status404NotFound))
.WithTags("Games")
.WithSummary("One game with every player's box score, highest points first.")
.Produces<CompetitionDetail>()
.ProducesProblem(StatusCodes.Status404NotFound);

// Every stat line for one player, plus their total.
api.MapGet("/stats/players/{playerID:int}", async (int playerID, IStatsRepository repo, CancellationToken ct) =>
{
    var stats = await repo.GetStatsForPlayerAsync(playerID, ct);
    return Results.Ok(new
    {
        playerID,
        competitionsPlayed = stats.Count,
        totalFantasyPoints = stats.Sum(s => s.FantasyPoints),
        stats
    });
})
.WithTags("Stats")
.WithSummary("Every stat line for one player, plus their total fantasy points.");

// Total fantasy points per player. The Leaderboard Service uses this to add up each team's roster.
// Leave playerIDs out to get every player that has stats.
api.MapGet("/stats/totals", async (string? playerIDs, IStatsRepository repo, CancellationToken ct) =>
{
    List<int>? ids = null;
    if (!string.IsNullOrWhiteSpace(playerIDs))
    {
        ids = [];
        foreach (var part in playerIDs.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, out var id) || id <= 0)
                return Results.Problem(title: "Bad playerIDs", detail: $"'{part}' is not a valid player ID. Use e.g. ?playerIDs=1,2,3", statusCode: StatusCodes.Status400BadRequest);
            ids.Add(id);
        }
        ids = ids.Distinct().ToList();
        if (ids.Count > 500)
            return Results.Problem(title: "Too many IDs", detail: "Ask for at most 500 players at a time.", statusCode: StatusCodes.Status400BadRequest);
    }

    return Results.Ok(await repo.GetTotalsAsync(ids, ct));
})
.WithTags("Stats")
.WithSummary("Total fantasy points per player (comma-separated IDs, e.g. 1,5,9). The Leaderboard Service calls this.")
.Produces<List<PlayerTotal>>()
.ProducesProblem(StatusCodes.Status400BadRequest);

// Correct one stat line. Fantasy points are recalculated and the leaderboard is notified.
api.MapPut("/stats/{statID:int}", async (
    int statID,
    UpdateStatRequest body,
    IStatsRepository repo,
    LeaderboardClient leaderboard,
    CancellationToken ct) =>
{
    if (StatGenerator.Validate(body) is { } error)
        return Results.Problem(title: "Invalid stats", detail: error, statusCode: StatusCodes.Status400BadRequest);

    var fantasyPoints = StatGenerator.CalculateFantasyPoints(
        body.Points, body.Rebounds, body.Assists, body.Steals, body.Blocks, body.Turnovers);
    var updated = await repo.UpdateStatAsync(statID, body, fantasyPoints, ct);
    if (updated is null)
        return Results.Problem(title: "Not found", detail: $"Stat {statID} does not exist.", statusCode: StatusCodes.Status404NotFound);

    var notification = await leaderboard.NotifyStatsUpdatedAsync(updated.CompetitionID, [updated.PlayerID], ct);
    return Results.Ok(new { stat = updated, leaderboard = notification });
})
.WithTags("Stats")
.WithSummary("Correct one stat line. Fantasy points are recalculated and the leaderboard is notified.")
.ProducesProblem(StatusCodes.Status400BadRequest)
.ProducesProblem(StatusCodes.Status404NotFound);

app.Run();