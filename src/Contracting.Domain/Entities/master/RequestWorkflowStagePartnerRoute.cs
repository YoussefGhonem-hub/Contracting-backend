using Contracting.Domain.Common;

namespace Contracting.Domain.Entities.master
{
    /// <summary>
    /// One row of a partner-routed stage's routing table: "at this stage, a request raised by
    /// someone from <see cref="PartnerId"/> goes to <see cref="DepartmentId"/>".
    ///
    /// Only read when the stage's <see cref="RequestWorkflowStage.RoutingMode"/> is
    /// <c>ByRequesterPartner</c>. Rows live and die with their stage: editing a workflow creates a
    /// new version with a fresh set of stages, so these are copied forward rather than mutated,
    /// which keeps a request that is mid-approval on the routing table it started under.
    ///
    /// A partner with no row here is not an error — the stage's own
    /// <see cref="RequestWorkflowStage.DepartmentId"/> is the fallback, so a request can never be
    /// stranded by incomplete configuration.
    /// </summary>
    public class RequestWorkflowStagePartnerRoute : BaseAuditableEntity
    {
        public Guid RequestWorkflowStageId { get; set; }
        public RequestWorkflowStage? RequestWorkflowStage { get; set; }

        public Guid PartnerId { get; set; }
        public Partner? Partner { get; set; }

        /// <summary>The department that reviews this stage for that partner.</summary>
        public Guid DepartmentId { get; set; }
        public Department? Department { get; set; }
    }
}
