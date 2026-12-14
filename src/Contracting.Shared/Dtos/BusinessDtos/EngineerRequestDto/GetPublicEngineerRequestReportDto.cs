using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;

namespace Contracting.Shared.BusinessDtos.EngineerRequestDto
{
    // Payload for the public (anonymous) printable request report.
    public class GetPublicEngineerRequestReportDto
    {
        public GetAllEngineerRequestDto Request { get; set; } = new();
        public DateTimeOffset CreatedDate { get; set; }
        public RequestSignatoryDto? Creator { get; set; }
        public RequestSignatoryDto? Approver { get; set; }

        /// <summary>
        /// Where the request stands in its review workflow, when it runs one: the same stage
        /// stepper the authenticated <c>GET /api/EngineerRequest/{id}/workflow-state</c> returns.
        /// <c>HasWorkflow = false</c> for a request with no workflow — the report then reads from
        /// the status alone, as it always did.
        ///
        /// The per-caller action flags (CanApprove, CanReject, CanReturn, CanRequestInfo,
        /// CanAdjustItems, BlockedReason) are always off here: this endpoint is anonymous, so there
        /// is no caller to grant anything to. Nobody acts from a printed report.
        /// </summary>
        public RequestWorkflowStateDto Workflow { get; set; } = new();
    }

    public class RequestSignatoryDto
    {
        public Guid? EngineerId { get; set; }
        public string? NameEn { get; set; }
        public string? NameAr { get; set; }
        public string? Position { get; set; }
        // Pre-signed URL — re-issued on every call because S3 links expire
        public string? SignatureUrl { get; set; }
        public DateTimeOffset? SignedDate { get; set; }
        // "Created" for the creator; "Approved" / "Rejected" for the deciding engineer
        public string? Decision { get; set; }
    }
}
