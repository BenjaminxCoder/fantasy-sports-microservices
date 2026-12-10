namespace TeamManagementService.DTOs
{
    public class RosterUpdateDto
    {
        public int PlayerId { get; set; }
        public int TeamId { get; set; }
        public string Action { get; set; } = string.Empty;
    }
}