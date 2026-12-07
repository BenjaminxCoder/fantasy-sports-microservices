using Microsoft.EntityFrameworkCore;
using PlayerManagementService.Models;

namespace PlayerManagementService.Data
{
    public class PlayerDbContext : DbContext
    {
        public PlayerDbContext(DbContextOptions<PlayerDbContext> options) : base(options)
        {
        }

        public DbSet<Player> Players { get; set; }
    }
}