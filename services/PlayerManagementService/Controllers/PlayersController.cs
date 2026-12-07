using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PlayerManagementService.Data;
using PlayerManagementService.Models;

namespace PlayerManagementService.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PlayersController : ControllerBase
    {
        private readonly PlayerDbContext _context;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<PlayersController> _logger;

        public PlayersController(
            PlayerDbContext context,
            IHttpClientFactory httpClientFactory,
            IConfiguration configuration,
            ILogger<PlayersController> logger)
        {
            _context = context;
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
            _logger = logger;
        }

        // GET: api/players [supports optional ?availableOnly=true or ?teamId=1]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<Player>>> GetPlayers(
            [FromQuery] bool? availableOnly = null,
            [FromQuery] int? teamId = null)
        {
            var query = _context.Players.AsQueryable();

            if (availableOnly == true)
                query = query.Where(p => !p.IsDrafted);

            if (teamId.HasValue)
                query = query.Where(p => p.TeamId == teamId.Value);

            return Ok(await query.ToListAsync());
        }

        // GET: api/players/5
        [HttpGet("{id}")]
        public async Task<ActionResult<Player>> GetPlayer(int id)
        {
            var player = await _context.Players.FindAsync(id);
            if (player == null)
                return NotFound(new { message = $"Player with ID {id} not found." });

            return Ok(player);
        }

        // POST: api/players/draft
        [HttpPost("draft")]
        public async Task<IActionResult> DraftPlayer([FromBody] DraftRequest request)
        {
            var player = await _context.Players.FindAsync(request.PlayerId);
            if (player == null)
                return NotFound(new { message = $"Player with ID {request.PlayerId} not found." });

            if (player.IsDrafted)
                return BadRequest(new { message = $"{player.Name} is already drafted to Team {player.TeamId}." });

            player.IsDrafted = true;
            player.TeamId = request.TeamId;
            await _context.SaveChangesAsync();

            // Notify Team Management Service  [won't crash if that service is offline]
            var notificationStatus = await NotifyTeamServiceAsync(player, "drafted");

            return Ok(new
            {
                message = $"{player.Name} successfully drafted to Team {request.TeamId}.",
                player,
                teamServiceNotified = notificationStatus
            });
        }

        // POST: api/players/release
        [HttpPost("release")]
        public async Task<IActionResult> ReleasePlayer([FromBody] DraftRequest request)
        {
            var player = await _context.Players.FindAsync(request.PlayerId);
            if (player == null)
                return NotFound(new { message = $"Player with ID {request.PlayerId} not found." });

            if (!player.IsDrafted || player.TeamId != request.TeamId)
                return BadRequest(new { message = $"{player.Name} is not currently on Team {request.TeamId}." });

            player.IsDrafted = false;
            player.TeamId = null;
            await _context.SaveChangesAsync();

            var notificationStatus = await NotifyTeamServiceAsync(player, "released");

            return Ok(new
            {
                message = $"{player.Name} released back to the free agent pool.",
                player,
                teamServiceNotified = notificationStatus
            });
        }

        private async Task<bool> NotifyTeamServiceAsync(Player player, string action)
        {
            var teamServiceUrl = _configuration["ServiceUrls:TeamManagementService"];
            if (string.IsNullOrWhiteSpace(teamServiceUrl))
                return false;

            try
            {
                var client = _httpClientFactory.CreateClient();
                var payload = new
                {
                    playerId = player.PlayerId,
                    playerName = player.Name,
                    teamId = player.TeamId,
                    action
                };

                var response = await client.PostAsJsonAsync($"{teamServiceUrl}/api/teams/roster-update", payload);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                _logger.LogWarning($"Could not reach Team Management Service: {ex.Message}");
                return false;
            }
        }
    }
}