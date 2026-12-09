using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TeamManagementService.Data;
using TeamManagementService.Models;
using TeamManagementService.DTOs;

namespace TeamManagementService.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TeamsController : ControllerBase
    {
        private readonly TeamDbContext _context;

        public TeamsController(TeamDbContext context)
        {
            _context = context;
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


    }
}