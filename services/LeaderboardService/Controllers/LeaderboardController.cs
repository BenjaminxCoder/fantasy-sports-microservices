using LeaderboardService.Models;
using LeaderboardService.Services;
using Microsoft.AspNetCore.Mvc;

namespace LeaderboardService.Controllers;

[ApiController]
[Route("api/leaderboard")]
public class LeaderboardController : ControllerBase
{
    private readonly RankingService _rankingService;
    private readonly LeaderboardStorageService _storageService;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<LeaderboardController> _logger;

    public LeaderboardController(
        RankingService rankingService,
        LeaderboardStorageService storageService,
        IWebHostEnvironment environment,
        ILogger<LeaderboardController> logger)
    {
        _rankingService = rankingService;
        _storageService = storageService;
        _environment = environment;
        _logger = logger;
    }

    [HttpPost("preview")]
    public ActionResult<List<LeaderboardEntry>> Preview(
        [FromBody] List<LeaderboardEntry> teams)
    {
        if (teams.Count == 0)
        {
            return BadRequest("Please provide at least one team.");
        }

        if (teams.Select(t => t.TeamId).Distinct().Count() != teams.Count)
        {
            return BadRequest("Each team must have a unique TeamId.");
        }

        return Ok(_rankingService.RankTeams(teams));
    }

    // Return the most recently saved leaderboard.
    [HttpGet]
    public async Task<IActionResult> GetLatest(
        CancellationToken cancellationToken)
    {
        try
        {
            var snapshots = await _storageService.GetLatestAsync(
                cancellationToken);

            return Ok(snapshots);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to read leaderboard snapshots.");

            return StatusCode(503,
                "Unable to load the saved leaderboard. Please try again.");
        }
    }

    // Allow sample scores to be saved only during local development.
    [HttpPost("test-snapshot")]
    public async Task<IActionResult> SaveTestSnapshot(
        [FromBody] List<LeaderboardEntry> teams,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
        {
            return NotFound();
        }

        try
        {
            var refreshId = await _storageService.SaveAsync(
                teams, cancellationToken);

            return Ok(new
            {
                message = "Leaderboard snapshot saved.",
                refreshId
            });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to save leaderboard snapshots.");

            return StatusCode(503,
                "Unable to save the leaderboard. Please try again.");
        }
    }
}