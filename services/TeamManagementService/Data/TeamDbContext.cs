using Microsoft.EntityFrameworkCore;
using TeamManagementService.Models;

namespace TeamManagementService.Data
{
    public class TeamDbContext : DbContext
    {
        public TeamDbContext(DbContextOptions<TeamDbContext> options)
            : base(options)
        {
        }

        public DbSet<Team> Teams { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.HasDefaultSchema("teams");

            base.OnModelCreating(modelBuilder);
        }
    }
}