namespace Contracting.Domain.Common
{
    /// <summary>
    /// A business record that belongs to one branch (= one country: Egypt, UAE).
    ///
    /// The branch is stamped on the row itself instead of being derived through a join every time,
    /// because the obvious sources are unreliable: <see cref="DepartmentId"/> moves as a workflow
    /// advances, and a transfer request may have no department at all. One indexed column turns
    /// every country-scoped list, count and dashboard into a plain <c>WHERE BranchId IN (…)</c>.
    ///
    /// <see cref="BranchId"/> is filled in by <c>ApplicationDbContext.SaveChangesAsync</c> when a
    /// row is added without one (and refreshed when its department moves), from — in order — the
    /// department, the project, then the requester's department. Callers never have to set it.
    /// </summary>
    public interface IBranchScoped
    {
        Guid? BranchId { get; set; }

        /// <summary>The department currently holding the record — first choice for the branch.</summary>
        Guid? DepartmentId { get; }

        /// <summary>The project the record is about — used when there is no department.</summary>
        Guid? BranchSourceProjectId { get; }

        /// <summary>The engineer who raised it — their department's branch is the last resort.</summary>
        Guid? BranchSourceRequesterId { get; }
    }
}
