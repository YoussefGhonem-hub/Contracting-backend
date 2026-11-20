using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;

namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    public class TakeActionRequestDto
    {
        /// <summary>
        /// For a workflow-driven request: <c>approve</c>, <c>return</c> or <c>reject</c> (see
        /// <c>WorkflowActions</c>). The stage decides the resulting status, so
        /// <see cref="statusId"/> is rejected on those requests. Leave null for a request with no
        /// workflow and keep using <see cref="statusId"/> as before.
        /// </summary>
        public string? actionType { get; set; }

        /// <summary>
        /// With <c>actionType=return</c>: which earlier stage to send the request back to.
        /// Omit to go back exactly one stage.
        /// </summary>
        public Guid? toStageId { get; set; }

        /// <summary>
        /// Reason for the action. Required for <c>return</c> and <c>reject</c> — someone
        /// downstream has to act on it.
        /// </summary>
        public string? comments { get; set; }

        public Guid? statusId { get; set; }
        public Guid? assignToId { get; set; }
        public int? timeDuration { get; set; }
        public DateTime? startDate { get; set; }
        public DateTime? endDate { get; set; }
        public ICollection<CrearteEngineerRequestNotesDto>? EngineerRequestNotes { get; set; }
        public List<EngineerRequestSpecialFieldItemReceiptDto> SpecialFieldItems { get; set; } = new();
    }

    public class EngineerRequestSpecialFieldItemReceiptDto
    {
        public Guid ItemId { get; set; }
        public int ReceivedQuantity { get; set; }
    }
}
