using Contracting.Domain.Common;

namespace Contracting.Domain.Entities.master
{
    /// <summary>
    /// A configurable approval workflow for one request type in one branch: an ordered list of
    /// stages, each owned by a department, that a request must pass through in sequence.
    ///
    /// Versioned. Editing a workflow never mutates the stages in place — it deactivates the
    /// current version and creates the next one — because a request in flight keeps pointing at
    /// the version it started on. Without that, adding or reordering a stage would corrupt every
    /// request currently mid-approval.
    /// </summary>
    public class RequestWorkflow : BaseAuditableEntity
    {
        public Guid BranchId { get; set; }
        public Branch? Branch { get; set; }

        /// <summary>One of <c>RequestTypeKeys.Workflowable</c>.</summary>
        public string RequestType { get; set; } = string.Empty;

        /// <summary>1-based. Incremented each time an admin edits the workflow.</summary>
        public int Version { get; set; } = 1;

        /// <summary>
        /// Only the active version is attached to new requests. At most one active version per
        /// (branch, request type).
        /// </summary>
        public bool IsActive { get; set; } = true;

        public string? NameEn { get; set; }
        public string? NameAr { get; set; }

        public ICollection<RequestWorkflowStage> Stages { get; set; } = new List<RequestWorkflowStage>();
    }
}
