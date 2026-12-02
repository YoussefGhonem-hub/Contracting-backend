namespace Contracting.Shared.BusinessDtos.TransferRequestDto
{
    /// <summary>Reassigns a transfer request to a different engineer (status unchanged).</summary>
    public class ReassignTransferRequestDto
    {
        public Guid AssignedToId { get; set; }
        public string? Comments { get; set; }
    }
}
