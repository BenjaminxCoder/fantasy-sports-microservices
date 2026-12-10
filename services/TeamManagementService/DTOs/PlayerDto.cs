namespace TeamManagementService.DTOs
{
    public class PlayerDto
    {
        public int PlayerId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Position { get; set; } = string.Empty;
        public bool IsDrafted { get; set; }
        public int? TeamId { get; set; }
    }
}