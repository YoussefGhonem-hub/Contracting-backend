using Microsoft.AspNetCore.Http;

namespace Contracting.Shared.BusinessDtos.FinancialClearanceDto
{
    public class FinancialClearanceActionDto
    {
        /// <summary>Assign | Submit | Review | Approve | Close | Reject | MissingInfo</summary>
        public string ActionType { get; set; } = string.Empty;
        public string? Comments { get; set; }

        /// <summary>
        /// With a configured stage workflow: ActionType may be approve / return / reject, and this
        /// names the earlier stage to return to (omit to go back exactly one stage).
        /// </summary>
        public Guid? ToStageId { get; set; }
        public Guid? AssignedToId { get; set; }
        /// <summary>Optional file to attach alongside this action (e.g. receipt when closing).</summary>
        public IFormFile? Attachments { get; set; }
        /// <summary>Invoice | Receipt | Supporting — optional label for the attached file.</summary>
        public string? AttachmentType { get; set; }
    }
}
