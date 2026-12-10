using LeaderboardService.Services;
using Microsoft.AspNetCore.Mvc;

namespace LeaderboardService.Controllers;

[ApiController]
[Route("api/integration")]
public class IntegrationController : ControllerBase
{
    private readonly TeamApiClient _teamClient;
    private readonly IWebHostEnvironment _environment;

    public IntegrationController(
        TeamApiClient teamClient,
        IWebHostEnvironment environment)
    {
        _teamClient = teamClient;
        _environment = environment;
    }

    // Test communication with the Team Service locally.
    [HttpGet("teams")]
    public async Task<IActionResult> GetTeams(
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
        {
            return NotFound();
        }

        try
        {
            var teams = await _teamClient.GetTeamsAsync(cancellationToken);
            return Ok(teams);
        }
        catch (HttpRequestException)
        {
            return StatusCode(503, "The Team Service is unavailable.");
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(504, "The Team Service took too long to respond.");
        }
    }


    // Test the Player Service connection using its configured API key.
    [HttpGet("players")]
    public async Task<IActionResult> GetPlayers(
        [FromServices] PlayerApiClient playerClient,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
        {
            return NotFound();
        }

        try
        {
            var players = await playerClient.GetPlayersAsync(cancellationToken);
            return Ok(players);
        }
        catch (HttpRequestException)
        {
            return StatusCode(503, "The Player Service request failed.");
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(504, "The Player Service took too long to respond.");
        }
    }

}
