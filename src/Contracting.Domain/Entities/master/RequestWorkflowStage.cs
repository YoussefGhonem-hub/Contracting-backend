using Contracting.Domain.Common;

namespace Contracting.Domain.Entities.master
{
    /// <summary>
    /// One step in a <see cref="RequestWorkflow"/>. Deliberately thin — order, department,
    /// status and two flags — so configuration stays something an admin can reason about.
    /// </summary>
    public class RequestWorkflowStage : BaseAuditableEntity
    {
        public Guid RequestWorkflowId { get; set; }
        public RequestWorkflow? RequestWorkflow { get; set; }

        /// <summary>1-based position, contiguous within the workflow.</summary>
        public int Sequence { get; set; }

        /// <summary>
        /// The department that owns the request while it sits at this stage. Advancing a stage
        /// moves the request into the next stage's department, which is what puts it in that
        /// department's queue.
        /// </summary>
        public Guid DepartmentId { get; set; }
        public Department? Department { get; set; }

        /// <summary>
        /// The <c>master.Statuses</c> row the request shows while it sits here. Pointing stages at
        /// statuses keeps every existing status-driven screen, filter and report working. Several
        /// stages may share one status, or each can have its own.
        /// </summary>
        public Guid StatusId { get; set; }
        public Status? Status { get; set; }

        public string? NameEn { get; set; }
        public string? NameAr { get; set; }

        /// <summary>
        /// This stage may adjust approved quantities and exclude line items — the Cost Control /
        /// Finance review step.
        /// </summary>
        public bool CanAdjustItems { get; set; }

        /// <summary>Approving this stage completes the request. Exactly one per workflow, and last.</summary>
        public bool IsFinal { get; set; }
    }
}
