using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.business
{
    public class EngineerRequestActivite : BaseAuditableEntity
    {
        public Guid? EngineerRequestId { get; set; }
        public EngineerRequest? EngineerRequest { get; set; }
        public Guid? EngineerId { get; set; }
        public Engineer? Engineer { get; set; }
        public Guid? StatusId { get; set; }
        public Status? Status { get; set; }

        /// <summary>
        /// Status the request was in before this activity. The other three request types already
        /// recorded From/To; this table only ever recorded the result, which made it impossible to
        /// reconstruct a stage history. Null on rows written before this column existed.
        /// </summary>
        public Guid? FromStatusId { get; set; }
        public Status? FromStatus { get; set; }

        // Workflow stage this activity moved the request from / to. Both null when the request is
        // not workflow-driven. Together with ActionType these are what the stage stepper is built from.
        public Guid? FromStageId { get; set; }
        public RequestWorkflowStage? FromStage { get; set; }
        public Guid? ToStageId { get; set; }
        public RequestWorkflowStage? ToStage { get; set; }

        public string? ActionType { get; set; } // Created, StatusChanged, Assigned, StageApproved, StageReturned, …
        public string? Comments { get; set; }
    }
}
