using System.ComponentModel.DataAnnotations;

namespace TeamManagementService.DTOs
{
    public class CreateTeamDto
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string OwnerName { get; set; } = string.Empty;
    }
}