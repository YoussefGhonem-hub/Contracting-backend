using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.business
{
    public class FinancialClearance : BaseAuditableEntity, IWorkflowDrivenRequest, IBranchScoped
    {
        /// <summary>The branch (country) this clearance belongs to. Stamped on save — see <see cref="IBranchScoped"/>.</summary>
        public Guid? BranchId { get; set; }
        Guid? IBranchScoped.BranchSourceProjectId => ProjectId;
        Guid? IBranchScoped.BranchSourceRequesterId => RequestedById;

        public string? ClearanceNumber { get; set; }
        public string? EmployeeName { get; set; }

        /// <summary>The department that owns this clearance right now — moves as workflow stages advance.</summary>
        public Guid? DepartmentId { get; set; }
        public Department? Department { get; set; }

        /// <summary>Department it was originally submitted to. Null on pre-workflow rows.</summary>
        public Guid? OriginDepartmentId { get; set; }
        public Department? OriginDepartment { get; set; }

        /// <summary>The workflow version this clearance is running. Null = no workflow (legacy behaviour).</summary>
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

        public Guid? ProjectId { get; set; }
        public Project? Project { get; set; }
        public DateTime RequestDate { get; set; }
        // Clearance period the advance covers. Both are required on new requests
        // (validated at the service layer); nullable here so pre-existing rows remain valid.
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public decimal AdvanceAmount { get; set; }
        public decimal SpentAmount { get; set; }
        public decimal RemainingAmount { get; set; }
        public string? Notes { get; set; }
        public Guid? StatusId { get; set; }
        public Status? Status { get; set; }
        public Guid? RequestedById { get; set; }
        public Engineer? RequestedBy { get; set; }
        // Engineer the request is assigned to (set by the team lead via assign/reassign).
        public Guid? AssignedToId { get; set; }
        public Engineer? AssignedTo { get; set; }

        public ICollection<FinancialClearanceItem> Items { get; set; } = new List<FinancialClearanceItem>();
        public ICollection<FinancialClearanceAttachment> Attachments { get; set; } = new List<FinancialClearanceAttachment>();
        public ICollection<FinancialClearanceActivity> Activities { get; set; } = new List<FinancialClearanceActivity>();
    }
}
