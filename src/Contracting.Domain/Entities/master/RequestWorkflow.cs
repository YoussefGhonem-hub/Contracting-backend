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

        /// <summary>
        /// Which department's requests this workflow governs.
        ///
        /// <c>null</c> — the branch-wide default for this request type: it applies to every
        /// department that has no workflow of its own. Every workflow configured before
        /// per-department workflows existed is one of these, which is why the column is nullable
        /// rather than required.
        ///
        /// Set — an override used only when the request is addressed to that department. The
        /// department meant here is the one the request was **submitted to** (what becomes
        /// <c>OriginDepartmentId</c>), not the requester's own department: "requests that go to
        /// Purchasing take this path" rather than "requests raised by Site take this path".
        ///
        /// Resolution is therefore: the addressed department's own workflow, else the branch
        /// default, else no workflow at all. Deactivating an override makes that department fall
        /// back to the default on its own.
        /// </summary>
        public Guid? DepartmentId { get; set; }
        public Department? Department { get; set; }

        /// <summary>1-based. Incremented each time an admin edits the workflow.</summary>
        public int Version { get; set; } = 1;

        /// <summary>
        /// Only the active version is attached to new requests. At most one active version per
        /// (branch, request type, department) — with the branch default counting as its own slot.
        /// </summary>
        public bool IsActive { get; set; } = true;

        public string? NameEn { get; set; }
        public string? NameAr { get; set; }

        public ICollection<RequestWorkflowStage> Stages { get; set; } = new List<RequestWorkflowStage>();
    }
}
