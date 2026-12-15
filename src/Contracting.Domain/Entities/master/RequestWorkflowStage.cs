using Contracting.Domain.Common;
using Contracting.Shared.Constants;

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
        ///
        /// Required on a <see cref="StageRoutingModes.Fixed"/> stage — it is the only thing that
        /// stage has to go on.
        ///
        /// On a <see cref="StageRoutingModes.ByRequesterPartner"/> stage it is the fallback for a
        /// requester whose partner has no row in <see cref="PartnerRoutes"/>, and it is
        /// **optional**: leaving it null declares the stage to be partner-only. A requester with no
        /// partner — or one whose partner is not routed here — then has no department to review
        /// them at this step, so the stage is skipped and the request goes straight to the next
        /// stage that does resolve. The stage stays visible in the stepper, marked skipped with the
        /// reason, so nobody has to guess why the request jumped a step.
        ///
        /// A workflow where *every* stage could be skipped is refused when it is saved, so a
        /// request can still never be stranded with nowhere to go.
        /// </summary>
        public Guid? DepartmentId { get; set; }
        public Department? Department { get; set; }

        /// <summary>
        /// How this stage picks its department — one of <see cref="StageRoutingModes"/>.
        /// <c>Fixed</c> (the default, and what every pre-existing stage is) always uses
        /// <see cref="DepartmentId"/>. <c>ByRequesterPartner</c> looks the requester's partner up in
        /// <see cref="PartnerRoutes"/> instead.
        ///
        /// This is per-stage on purpose: the client wanted partner routing available at any step of
        /// a workflow — first, second or third — with the other steps staying ordinary.
        /// </summary>
        public string RoutingMode { get; set; } = StageRoutingModes.Fixed;

        /// <summary>
        /// Partner → department map, read only under <c>ByRequesterPartner</c>. Empty is legal and
        /// simply means the stage behaves like a fixed one.
        /// </summary>
        public ICollection<RequestWorkflowStagePartnerRoute> PartnerRoutes { get; set; }
            = new List<RequestWorkflowStagePartnerRoute>();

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
