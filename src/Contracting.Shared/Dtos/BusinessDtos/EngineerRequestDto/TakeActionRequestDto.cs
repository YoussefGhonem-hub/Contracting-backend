using Contracting.Shared.BusinessDtos.EngineerRequestNotesDtos;

namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    public class TakeActionRequestDto
    {
        /// <summary>
        /// For a workflow-driven request: <c>approve</c>, <c>return</c>, <c>reject</c>,
        /// <c>missing_info</c> or <c>reopen</c> (see <c>WorkflowActions</c>). The stage decides the
        /// resulting status, so <see cref="statusId"/> is rejected on those requests. Leave null for
        /// a request with no workflow and keep using <see cref="statusId"/> as before.
        ///
        /// <c>reopen</c> is the only one that applies after the workflow has finished — it is how
        /// the department holding a completed request sends it back for another review.
        /// </summary>
        public string? actionType { get; set; }

        /// <summary>
        /// With <c>actionType=return</c>: which earlier stage to send the request back to.
        /// Omit to go back exactly one stage.
        ///
        /// With <c>actionType=reopen</c>: which stage to reopen the finished request at. Omit to
        /// use the last stage that can adjust line items — see
        /// <c>RequestWorkflowStateDto.ReopenableStageIds</c>.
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
