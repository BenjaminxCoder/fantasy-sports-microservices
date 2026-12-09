using System.ComponentModel.DataAnnotations.Schema;

namespace PlayerManagementService.Models
{
    [Table("Players", Schema = "players")]
    public class Player
    {
        public int PlayerId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Position { get; set; } = string.Empty;
        public bool IsDrafted { get; set; } = false;
        public int? TeamId { get; set; } // Null if undrafted
    }
}