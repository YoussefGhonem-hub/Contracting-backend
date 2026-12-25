using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.business
{
    public class EngineerRequest : BaseAuditableEntity, IWorkflowDrivenRequest, IBranchScoped
    {
        /// <summary>The branch (country) this request belongs to. Stamped on save — see <see cref="IBranchScoped"/>.</summary>
        public Guid? BranchId { get; set; }
        Guid? IBranchScoped.BranchSourceProjectId => ProjectId;
        Guid? IBranchScoped.BranchSourceRequesterId => EngineerId;

        public Guid? ProjectId { get; set; }
        public Project? Project { get; set; }

        /// <summary>
        /// The department that owns this request right now. When a stage workflow is attached this
        /// moves as the request advances; <see cref="OriginDepartmentId"/> keeps where it started.
        /// </summary>
        public Guid? DepartmentId { get; set; }
        public Department? Department { get; set; }

        /// <summary>Department the request was originally submitted to. Null on pre-workflow rows.</summary>
        public Guid? OriginDepartmentId { get; set; }
        public Department? OriginDepartment { get; set; }

        /// <summary>The workflow version this request is running. Null = no workflow (legacy behaviour).</summary>
        public Guid? WorkflowId { get; set; }
        public RequestWorkflow? Workflow { get; set; }

        /// <summary>The stage the request is currently sitting at. Null = no workflow.</summary>
        public Guid? CurrentStageId { get; set; }
        public RequestWorkflowStage? CurrentStage { get; set; }

        Guid? IWorkflowDrivenRequest.WorkflowStatusId
        {
            get => StatusId;
            set { if (value.HasValue) StatusId = value.Value; }
        }

        Guid? IWorkflowDrivenRequest.WorkflowAssignedToId => assignToId;
        Guid? IWorkflowDrivenRequest.WorkflowRequesterId => EngineerId;

        public Guid? PriorityId { get; set; }
        public Priority? Priority { get; set; }
        public Guid? EngineerId { get; set; }
        public Engineer? Engineer { get; set; }
        public string RequestType { get; set; } = "EngineerRequest";
        public string? RequestTitle { get; set; }
        public string? Descreption { get; set; }
        public int timeDuration { get; set; }
        public Guid StatusId { get; set; }
        public Status Status { get; set; }
        public Guid? assignToId { get; set; }
        public Engineer? assignTo { get; set; }
        public DateTime? startDate { get; set; }
        public DateTime? endDate { get; set; }
        public bool IsDeliveryDateConfirmed { get; set; }
        // True when office engineer marks as complete but site engineer hasn't confirmed receipt yet
        public bool NeedsReceiptConfirmation { get; set; }
        public ICollection<EngineerRequestNotes> EngineerRequestNotes { get; set; }
        public ICollection<EngineerRequestActivite> EngineerRequestActivites { get; set; }
        public ICollection<EngineerRequestAttachment> EngineerRequestAttachments { get; set; }
        public ICollection<EngineerRequestSpecialFieldValue> SpecialFieldValues { get; set; } = new List<EngineerRequestSpecialFieldValue>();
        public ICollection<EngineerRequestSpecialFieldItem> SpecialFieldItems { get; set; } = new List<EngineerRequestSpecialFieldItem>();
        public ICollection<EngineerRequestSpecialFieldListItem> SpecialFieldListItems { get; set; } = new List<EngineerRequestSpecialFieldListItem>();

        // Goods receipt records (Purchase Request workflow)
        public ICollection<PurchaseRequestReceipt> PurchaseReceipts { get; set; } = new List<PurchaseRequestReceipt>();
    }
}
