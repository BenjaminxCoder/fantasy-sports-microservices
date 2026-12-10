using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TeamManagementService.Data;
using TeamManagementService.Models;
using TeamManagementService.DTOs;
using System.Net.Http.Json;

namespace TeamManagementService.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TeamsController : ControllerBase
    {
        private readonly TeamDbContext _context;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;

        public TeamsController(
            TeamDbContext context,
            IHttpClientFactory httpClientFactory,
            IConfiguration configuration
            )
        {
            _context = context;
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<Team>>> GetTeams()
        {
            var teams = await _context.Teams.ToListAsync();

            return Ok(teams);
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<Team>> GetTeam(int id)
        {
            var team = await _context.Teams.FindAsync(id);

            if (team == null)
            {
                return NotFound(new { message = "Team not found." });
            }

            return Ok(team);
        }

        [HttpPost]
        public async Task<ActionResult<Team>> CreateTeam(CreateTeamDto dto)
        {
            var team = new Team
            {
                Name = dto.Name,
                OwnerName = dto.OwnerName,
                CreatedAt = DateTime.UtcNow
            };

            _context.Teams.Add(team);

            await _context.SaveChangesAsync();

            return CreatedAtAction(
                nameof(GetTeam),
                new { id = team.TeamId },
                team
            );
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateTeam(int id, UpdateTeamDto dto)
        {
            var team = await _context.Teams.FindAsync(id);

            if (team == null)
            {
                return NotFound(new { message = "Team not found." });
            }

            team.Name = dto.Name;
            team.OwnerName = dto.OwnerName;

            await _context.SaveChangesAsync();

            return NoContent();
        }

        [HttpGet("{id}/roster")]
        public async Task<IActionResult> GetRoster(int id)
        {
            var team = await _context.Teams.FindAsync(id);

            if (team == null)
            {
                return NotFound("Team not found.");
            }

            var playerServiceUrl = _configuration["Services:PlayerServiceUrl"];
            var apiKey = _configuration["Services:PlayerServiceApiKey"];

            if (string.IsNullOrWhiteSpace(playerServiceUrl) ||
                string.IsNullOrWhiteSpace(apiKey))
            {
                return StatusCode(500, "Player Service is not configured.");
            }

            try
            {
                var client = _httpClientFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(10);
                client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

                var response = await client.GetAsync(
                    $"{playerServiceUrl.TrimEnd('/')}/api/players?teamId={id}");

                if (!response.IsSuccessStatusCode)
                {
                    return StatusCode(502, "Player Service returned an error.");
                }

                var players = await response.Content
                    .ReadFromJsonAsync<List<PlayerDto>>();

                return Ok(players);
            }
            catch (HttpRequestException)
            {
                return StatusCode(503, "Player Service is unavailable.");
            }
            catch (TaskCanceledException)
            {
                return StatusCode(504, "Player Service request timed out.");
            }
        }

        [HttpPost("roster-update")]
        public async Task<IActionResult> RosterUpdate(
            [FromBody] RosterUpdateDto request)
        {
            var team = await _context.Teams.FindAsync(request.TeamId);

            if (team == null)
            {
                return NotFound("Team not found.");
            }

            if (request.PlayerId <= 0)
            {
                return BadRequest("Invalid player ID.");
            }

            if (request.Action != "drafted" &&
                request.Action != "released")
            {
                return BadRequest("Invalid roster action.");
            }

            Console.WriteLine(
                $"Player {request.PlayerId} was {request.Action} " +
                $"for Team {request.TeamId}.");

            return Ok(new
            {
                message = "Roster update received.",
                playerId = request.PlayerId,
                teamId = request.TeamId,
                action = request.Action
            });
        }

    }
}