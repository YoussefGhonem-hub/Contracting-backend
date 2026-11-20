using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.business
{
    public class TransferRequestActivity : BaseAuditableEntity
    {
        public Guid TransferRequestId { get; set; }
        public TransferRequest? TransferRequest { get; set; }
        public Guid? EngineerId { get; set; }
        public Engineer? Engineer { get; set; }
        public Guid? FromStatusId { get; set; }
        public Status? FromStatus { get; set; }
        public Guid ToStatusId { get; set; }
        public Status? ToStatus { get; set; }

        // Workflow stage this activity moved the transfer from / to. Both null when it is not
        // workflow-driven.
        public Guid? FromStageId { get; set; }
        public RequestWorkflowStage? FromStage { get; set; }
        public Guid? ToStageId { get; set; }
        public RequestWorkflowStage? ToStage { get; set; }

        public string? ActionType { get; set; }
        public string? Comments { get; set; }
    }
}
