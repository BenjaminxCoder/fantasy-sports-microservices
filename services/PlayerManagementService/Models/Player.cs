namespace PlayerManagementService.Models
{
	public class Player
	{
		public int PlayerId { get; set; }
		public string Name { get; set; } = string.Empty;
		public string Position { get; set; } = string.Empty;
		public bool IsDrafted { get; set; } = false;
		public int? TeamId { get; set; } // Null if the player is not drafted to any team
	}
}