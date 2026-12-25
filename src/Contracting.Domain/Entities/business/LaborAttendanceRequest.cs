using Contracting.Domain.Common;
using Contracting.Domain.Entities.master;

namespace Contracting.Domain.Entities.business
{
    public class LaborAttendanceRequest : BaseAuditableEntity, IWorkflowDrivenRequest, IBranchScoped
    {
        /// <summary>The branch (country) this sheet belongs to. Stamped on save — see <see cref="IBranchScoped"/>.</summary>
        public Guid? BranchId { get; set; }
        Guid? IBranchScoped.BranchSourceProjectId => ProjectId;
        Guid? IBranchScoped.BranchSourceRequesterId => SupervisorId;

        public string? RequestNumber { get; set; }
        public Guid? ProjectId { get; set; }
        public Project? Project { get; set; }

        /// <summary>The department that owns this sheet right now — moves as workflow stages advance.</summary>
        public Guid? DepartmentId { get; set; }
        public Department? Department { get; set; }

        /// <summary>Department it was originally submitted to. Null on pre-workflow rows.</summary>
        public Guid? OriginDepartmentId { get; set; }
        public Department? OriginDepartment { get; set; }

        /// <summary>The workflow version this sheet is running. Null = no workflow (legacy behaviour).</summary>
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
        Guid? IWorkflowDrivenRequest.WorkflowRequesterId => SupervisorId;

        public string? SiteName { get; set; }
        public DateTime AttendanceDate { get; set; }
        public Guid? SupervisorId { get; set; }
        public Engineer? Supervisor { get; set; }
        public Guid? AssignedToId { get; set; }
        public Engineer? AssignedTo { get; set; }
        public string? Notes { get; set; }
        public Guid? StatusId { get; set; }
        public Status? Status { get; set; }

        public ICollection<LaborAttendanceRecord> Records { get; set; } = new List<LaborAttendanceRecord>();
        public ICollection<LaborAttendanceAttachment> Attachments { get; set; } = new List<LaborAttendanceAttachment>();
        public ICollection<LaborAttendanceActivity> Activities { get; set; } = new List<LaborAttendanceActivity>();
    }
}
