using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.business
{
    public class TransferRequest : BaseAuditableEntity, IWorkflowDrivenRequest, IBranchScoped
    {
        /// <summary>The branch (country) this request belongs to. Stamped on save — see <see cref="IBranchScoped"/>.</summary>
        public Guid? BranchId { get; set; }
        Guid? IBranchScoped.BranchSourceProjectId => SourceProjectId ?? DestinationProjectId;
        Guid? IBranchScoped.BranchSourceRequesterId => RequestedById;

        public string? RequestNumber { get; set; }
        public DateTime RequestDate { get; set; }

        // Transfer requests had no department of their own — the department was derived from
        // RequestedBy.Department. A stage workflow routes by department, so it needs a real
        // column. Backfilled from the requester's department by the migration.

        /// <summary>The department that owns this transfer right now — moves as workflow stages advance.</summary>
        public Guid? DepartmentId { get; set; }
        public Department? Department { get; set; }

        /// <summary>Department it was originally raised in. Null on pre-workflow rows.</summary>
        public Guid? OriginDepartmentId { get; set; }
        public Department? OriginDepartment { get; set; }

        /// <summary>The workflow version this transfer is running. Null = no workflow (legacy behaviour).</summary>
        public Guid? WorkflowId { get; set; }
        public RequestWorkflow? Workflow { get; set; }

        /// <summary>The stage it is currently sitting at. Null = no workflow.</summary>
        public Guid? CurrentStageId { get; set; }
        public RequestWorkflowStage? CurrentStage { get; set; }

        Guid? IWorkflowDrivenRequest.WorkflowStatusId
        {
            get => StatusId;
            set => StatusId = value;
        }

        Guid? IWorkflowDrivenRequest.WorkflowAssignedToId => AssignedToId;
        Guid? IWorkflowDrivenRequest.WorkflowRequesterId => RequestedById;

        /// <summary>
        /// Engineer the request is assigned to, set by the team lead via assign/reassign — the same
        /// field the other request types carry. Nullable, so every row that predates it is valid
        /// and an unassigned request behaves exactly as it always did.
        /// </summary>
        public Guid? AssignedToId { get; set; }
        public Engineer? AssignedTo { get; set; }

        public Guid? SourceProjectId { get; set; }
        public Project? SourceProject { get; set; }
        public string? SourceWarehouse { get; set; }
        public Guid? DestinationProjectId { get; set; }
        public Project? DestinationProject { get; set; }
        public string? DestinationWarehouse { get; set; }
        public Guid? RequestedById { get; set; }
        public Engineer? RequestedBy { get; set; }
        public string? Notes { get; set; }
        public Guid? StatusId { get; set; }
        public Status? Status { get; set; }

        // Set when status changes to Completed and department has NotifyOnTransferComplete = true.
        // Cleared when the creator acknowledges the completion.
        public bool NeedsAcknowledgment { get; set; }

        public ICollection<TransferRequestItem> Items { get; set; } = new List<TransferRequestItem>();
        public ICollection<TransferRequestAttachment> Attachments { get; set; } = new List<TransferRequestAttachment>();
        public ICollection<TransferRequestActivity> Activities { get; set; } = new List<TransferRequestActivity>();
    }
}
