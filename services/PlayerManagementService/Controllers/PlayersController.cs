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

        public PlayersController(
            PlayerDbContext context,
            IHttpClientFactory httpClientFactory,
            IConfiguration configuration)
        {
            _context = context;
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
        }

        // GET: api/players?availableOnly=true&teamId=1&position=Center
        [HttpGet]
        public async Task<ActionResult<IEnumerable<Player>>> GetPlayers(
            [FromQuery] bool? availableOnly,
            [FromQuery] int? teamId,
            [FromQuery] string? position)
        {
            var query = _context.Players.AsQueryable();

            if (availableOnly == true)
                query = query.Where(p => !p.IsDrafted);

            if (teamId.HasValue)
                query = query.Where(p => p.TeamId == teamId.Value);

            if (!string.IsNullOrWhiteSpace(position))
                query = query.Where(p => p.Position.ToLower() == position.ToLower());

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
                return NotFound(new { message = $"Player {request.PlayerId} not found." });

            if (player.IsDrafted)
                return BadRequest(new { message = $"{player.Name} is already drafted to Team {player.TeamId}." });

            player.IsDrafted = true;
            player.TeamId = request.TeamId;
            await _context.SaveChangesAsync();

            bool notified = await NotifyTeamServiceAsync(player.PlayerId, request.TeamId, "drafted");

            return Ok(new
            {
                message = $"{player.Name} drafted to Team {request.TeamId}.",
                player,
                teamServiceNotified = notified
            });
        }

        // POST: api/players/release
        [HttpPost("release")]
        public async Task<IActionResult> ReleasePlayer([FromBody] DraftRequest request)
        {
            var player = await _context.Players.FindAsync(request.PlayerId);
            if (player == null)
                return NotFound(new { message = $"Player {request.PlayerId} not found." });

            if (!player.IsDrafted || player.TeamId != request.TeamId)
                return BadRequest(new { message = $"{player.Name} is not currently on Team {request.TeamId}." });

            player.IsDrafted = false;
            player.TeamId = null;
            await _context.SaveChangesAsync();

            bool notified = await NotifyTeamServiceAsync(player.PlayerId, request.TeamId, "released");

            return Ok(new
            {
                message = $"{player.Name} released from Team {request.TeamId}.",
                player,
                teamServiceNotified = notified
            });
        }

        private async Task<bool> NotifyTeamServiceAsync(int playerId, int teamId, string action)
        {
            var teamServiceUrl = _configuration["Services:TeamServiceUrl"];
            if (string.IsNullOrWhiteSpace(teamServiceUrl))
                return false;

            try
            {
                var client = _httpClientFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(5);

                var apiKey = _configuration["ApiKey"];
                if (!string.IsNullOrWhiteSpace(apiKey))
                    client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

                var payload = new { playerId, teamId, action };
                var response = await client.PostAsJsonAsync($"{teamServiceUrl.TrimEnd('/')}/api/teams/roster-update", payload);
                return response.IsSuccessStatusCode;
            }
            catch
            {
                // Fault tolerance: Player draft/release succeeds even if Team Service is offline
                return false;
            }
        }
    }

    public class DraftRequest
    {
        public int PlayerId { get; set; }
        public int TeamId { get; set; }
    }
}