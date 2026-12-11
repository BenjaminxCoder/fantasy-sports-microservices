using System.Data.Common;
using System.Reflection.Metadata.Ecma335;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Data.SqlClient;

namespace PerformanceTrackingService;

public interface IDbConnectionFactory
{
    Task<DbConnection> OpenAsync(CancellationToken ct);
}

// azure sql.
// PerformanceDb is the connection string
public sealed class SqlConnectionFactory(IConfiguration config, ILogger<SqlConnectionFactory> logger) : IDbConnectionFactory
{
    private const int MaxAttempts = 3;

    public async Task<DbConnection> OpenAsync(CancellationToken ct)
    {
        var connectionString = config.GetConnectionString("PerformanceDb");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new DatabaseNotConfiguredException(
                "Connection string 'PerformanceDb' is not set. Add it in App Service > Environment variables > Connection strings " +
                "(or in Manage User Secrets when running locally).");
        }

        // azure sql retry
        for (int attempt = 1; ; attempt++)
        {
            var connection = new SqlConnection(connectionString);
            try
            {
                await connection.OpenAsync(ct);
                return connection;
            }
            catch (SqlException ex)
            {
                await connection.DisposeAsync();
                if (attempt >= MaxAttempts) throw;

                logger.LogWarning(ex, "Database connection attempt {Attempt} of {Max} failed; retrying", attempt, MaxAttempts);
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), ct);
            }
        }
    }
}

// interface
public interface IStatsRepository
{
    Task<CompetitionDetail> SaveCompetitionAsync(string name, IReadOnlyList<NewStat> stats, CancellationToken ct);
    Task<IReadOnlyList<Competition>> GetCompetitionsAsync(CancellationToken ct);
    Task<CompetitionDetail?> GetCompetitionAsync(int competitionID, CancellationToken ct);
    Task<IReadOnlyList<PlayerStat>> GetStatsForPlayerAsync(int playerID, CancellationToken ct);
    Task<IReadOnlyList<PlayerTotal>> GetTotalsAsync(IReadOnlyCollection<int>? playerIDs, CancellationToken ct);
    Task<PlayerStat?> UpdateStatAsync(int statID, UpdateStatRequest values, decimal fantasyPoints, CancellationToken ct);
    Task<bool> CanConnectAsync(CancellationToken ct);
}

// rest api functions
public sealed class StatsRepository(IDbConnectionFactory db, ILogger<StatsRepository> logger) : IStatsRepository
{
    private const string StatColumns =
        "StatID, CompetitionID, PlayerID, Points, Rebounds, Assists, Steals, Blocks, Turnovers, MinutesPlayed, FantasyPoints, RecordedAt";

    public async Task<CompetitionDetail> SaveCompetitionAsync(string name, IReadOnlyList<NewStat> stats, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        int competitionID;
        DateTime simulatedAt;
        await using (var cmd = Command(conn, tx,
            "INSERT INTO performance.Competitions (Name) OUTPUT INSERTED.CompetitionID, INSERTED.SimulatedAt VALUES (@Name);",
            ("@Name", name)))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            await reader.ReadAsync(ct);
            competitionID = reader.GetInt32(0);
            simulatedAt = AsUtc(reader.GetDateTime(1));
        }

        var saved = new List<PlayerStat>(stats.Count);
        foreach (var s in stats)
        {
            await using var cmd = Command(conn, tx,
                $"""
                INSERT INTO performance.PerformanceStats
                    (CompetitionID, PlayerID, Points, Rebounds, Assists, Steals, Blocks, Turnovers, MinutesPlayed, FantasyPoints)
                OUTPUT {Prefixed("INSERTED.")}
                VALUES
                    (@CompetitionID, @PlayerID, @Points, @Rebounds, @Assists, @Steals, @Blocks, @Turnovers, @MinutesPlayed, @FantasyPoints);
                """,
                ("@CompetitionID", competitionID),
                ("@PlayerID", s.PlayerID),
                ("@Points", s.Points),
                ("@Rebounds", s.Rebounds),
                ("@Assists", s.Assists),
                ("@Steals", s.Steals),
                ("@Blocks", s.Blocks),
                ("@Turnovers", s.Turnovers),
                ("@MinutesPlayed", s.MinutesPlayed),
                ("@FantasyPoints", s.FantasyPoints));
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);
            saved.Add(ReadStat(reader));
        }

        await tx.CommitAsync(ct);
        return new CompetitionDetail(new Competition(competitionID, name, simulatedAt, saved.Count), saved);
    }

    // returns list of games
    public async Task<IReadOnlyList<Competition>> GetCompetitionsAsync(CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var cmd = Command(conn, null, """
            SELECT c.CompetitionID, c.Name, c.SimulatedAt, COUNT(s.StatID) AS PlayerCount
            FROM performance.Competitions c
            LEFT JOIN performance.PerformanceStats s ON s.CompetitionID = c.CompetitionID
            GROUP BY c.CompetitionID, c.Name, c.SimulatedAt
            ORDER BY c.CompetitionID DESC;
            """);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var list = new List<Competition>();
        while (await reader.ReadAsync(ct))
            list.Add(ReadCompetition(reader));
        return list;
    }

    // get specific game
    public async Task<CompetitionDetail?> GetCompetitionAsync(int competitionID, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);

        Competition? competition = null;
        await using (var cmd = Command(conn, null, """
            SELECT c.CompetitionID, c.Name, c.SimulatedAt, COUNT(s.StatID) AS PlayerCount
            FROM performance.Competitions c
            LEFT JOIN performance.PerformanceStats s ON s.CompetitionID = c.CompetitionID
            WHERE c.CompetitionID = @CompetitionID
            GROUP BY c.CompetitionID, c.Name, c.SimulatedAt;
            """, ("@CompetitionID", competitionID)))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            if (await reader.ReadAsync(ct))
                competition = ReadCompetition(reader);
        }
        if (competition is null) return null;

        await using var statsCmd = Command(conn, null,
            $"SELECT {StatColumns} FROM performance.PerformanceStats WHERE CompetitionID = @CompetitionID ORDER BY Points DESC, FantasyPoints DESC, PlayerID;",
            ("@CompetitionID", competitionID));
        return new CompetitionDetail(competition, await ReadStatsAsync(statsCmd, ct));
    }

    // get stat for specific player
    public async Task<IReadOnlyList<PlayerStat>> GetStatsForPlayerAsync(int playerID, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var cmd = Command(conn, null,
            $"SELECT {StatColumns} FROM performance.PerformanceStats WHERE PlayerID = @PlayerID ORDER BY CompetitionID;",
            ("@PlayerID", playerID));
        return await ReadStatsAsync(cmd, ct);
    }

    // get total stats for players
    public async Task<IReadOnlyList<PlayerTotal>> GetTotalsAsync(IReadOnlyCollection<int>? playerIDs, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();

        var where = "";
        if (playerIDs is { Count: > 0 })
        {
            // One parameter per ID: @p0, @p1, ... (still fully parameterized).
            var names = playerIDs.Select((id, i) =>
            {
                var p = cmd.CreateParameter();
                p.ParameterName = $"@p{i}";
                p.Value = id;
                cmd.Parameters.Add(p);
                return p.ParameterName;
            });
            where = $"WHERE PlayerID IN ({string.Join(", ", names)})";
        }

        cmd.CommandText = $"""
            SELECT PlayerID, COUNT(*) AS CompetitionsPlayed, SUM(FantasyPoints) AS TotalFantasyPoints
            FROM performance.PerformanceStats
            {where}
            GROUP BY PlayerID
            ORDER BY TotalFantasyPoints DESC, PlayerID;
            """;

        var totals = new List<PlayerTotal>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
                totals.Add(new PlayerTotal(reader.GetInt32(0), reader.GetInt32(1), reader.GetDecimal(2)));
        }

        // Players who were asked about but have no stats yet come back with zeros, so callers don't have to special-case them.
        if (playerIDs is { Count: > 0 })
        {
            var found = totals.Select(t => t.PlayerID).ToHashSet();
            totals.AddRange(playerIDs.Where(id => !found.Contains(id)).Select(id => new PlayerTotal(id, 0, 0m)));
        }
        return totals;
    }

    // manually update stats
    public async Task<PlayerStat?> UpdateStatAsync(int statID, UpdateStatRequest v, decimal fantasyPoints, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var cmd = Command(conn, null,
            $"""
            UPDATE performance.PerformanceStats
            SET Points = @Points, Rebounds = @Rebounds, Assists = @Assists, Steals = @Steals, Blocks = @Blocks,
                Turnovers = @Turnovers, MinutesPlayed = @MinutesPlayed, FantasyPoints = @FantasyPoints
            OUTPUT {Prefixed("INSERTED.")}
            WHERE StatID = @StatID;
            """,
            ("@StatID", statID),
            ("@Points", v.Points),
            ("@Rebounds", v.Rebounds),
            ("@Assists", v.Assists),
            ("@Steals", v.Steals),
            ("@Blocks", v.Blocks),
            ("@Turnovers", v.Turnovers),
            ("@MinutesPlayed", v.MinutesPlayed),
            ("@FantasyPoints", fantasyPoints));
        var rows = await ReadStatsAsync(cmd, ct);
        return rows.Count > 0 ? rows[0] : null;
    }


    public async Task<bool> CanConnectAsync(CancellationToken ct)
    {
        try
        {
            await using var conn = await db.OpenAsync(ct);
            await using var cmd = Command(conn, null, "SELECT 1;");
            await cmd.ExecuteScalarAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is DbException or DatabaseNotConfiguredException)
        {
            logger.LogWarning(ex, "Health check could not reach the database");
            return false;
        }
    }

    // ---- helpers ----

    private static DbCommand Command(DbConnection conn, DbTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
    {
        var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        foreach (var (name, value) in parameters)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name;
            p.Value = value ?? DBNull.Value;
            cmd.Parameters.Add(p);
        }
        return cmd;
    }

    private static string Prefixed(string prefix) =>
        string.Join(", ", StatColumns.Split(", ").Select(c => prefix + c));

    private static async Task<IReadOnlyList<PlayerStat>> ReadStatsAsync(DbCommand cmd, CancellationToken ct)
    {
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var list = new List<PlayerStat>();
        while (await reader.ReadAsync(ct))
            list.Add(ReadStat(reader));
        return list;
    }

    private static PlayerStat ReadStat(DbDataReader r) => new(
        StatID: r.GetInt32(0),
        CompetitionID: r.GetInt32(1),
        PlayerID: r.GetInt32(2),
        Points: r.GetInt32(3),
        Rebounds: r.GetInt32(4),
        Assists: r.GetInt32(5),
        Steals: r.GetInt32(6),
        Blocks: r.GetInt32(7),
        Turnovers: r.GetInt32(8),
        MinutesPlayed: r.GetInt32(9),
        FantasyPoints: r.GetDecimal(10),
        RecordedAt: AsUtc(r.GetDateTime(11)));

    private static Competition ReadCompetition(DbDataReader r) => new(
        CompetitionID: r.GetInt32(0),
        Name: r.GetString(1),
        SimulatedAt: AsUtc(r.GetDateTime(2)),
        PlayerCount: r.GetInt32(3));

    // The tables store UTC (SYSUTCDATETIME), so mark it as UTC for the JSON output.
    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

// returns error instead of just blank 500 error
public sealed class DatabaseExceptionHandler(IProblemDetailsService problemDetails, ILogger<DatabaseExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        string? detail = exception switch
        {
            DatabaseNotConfiguredException e => e.Message,
            DbException => "Database error. Check the PerformanceDb connection string, the Azure SQL firewall rules, " +
                           "and that the performance tables have been created. Details are in the service log.",
            _ => null
        };
        if (detail is null) return false;

        logger.LogError(exception, "Database error while handling {Method} {Path}", context.Request.Method, context.Request.Path);

        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails =
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "Database unavailable",
                Detail = detail
            }
        });
    }
}