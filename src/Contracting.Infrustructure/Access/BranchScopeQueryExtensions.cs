using Contracting.Domain.Common;
using Contracting.Domain.Entities.client;
using Contracting.Domain.Entities.master;

namespace Contracting.Infrustructure.Access
{
    /// <summary>
    /// Limits a query to the caller's countries (<see cref="AccessContext.EffectiveBranchIds"/>).
    ///
    /// Applied explicitly at each call site instead of as an EF global query filter. On EF Core 8
    /// an entity has one filter, and the 89 <c>IgnoreQueryFilters()</c> calls that exist to include
    /// soft-deleted rows would silently drop the country restriction along with it.
    ///
    /// A null effective set means "no restriction" and returns the query untouched. Rows with no
    /// branch are excluded whenever a restriction applies, since they cannot be attributed to a
    /// country.
    /// </summary>
    public static class BranchScopeQueryExtensions
    {
        /// <summary>The four request types — filtered on their stamped BranchId.</summary>
        public static IQueryable<T> InScope<T>(this IQueryable<T> query, AccessContext access)
            where T : class, IBranchScoped
        {
            if (access.EffectiveBranchIds is null) return query;
            var ids = access.EffectiveBranchIds.ToList();
            return query.Where(r => r.BranchId != null && ids.Contains(r.BranchId.Value));
        }

        public static IQueryable<Branch> InScope(this IQueryable<Branch> query, AccessContext access)
        {
            if (access.EffectiveBranchIds is null) return query;
            var ids = access.EffectiveBranchIds.ToList();
            return query.Where(b => ids.Contains(b.Id));
        }

        public static IQueryable<Project> InScope(this IQueryable<Project> query, AccessContext access)
        {
            if (access.EffectiveBranchIds is null) return query;
            var ids = access.EffectiveBranchIds.ToList();
            return query.Where(p => p.BranchId != null && ids.Contains(p.BranchId.Value));
        }

        public static IQueryable<Department> InScope(this IQueryable<Department> query, AccessContext access)
        {
            if (access.EffectiveBranchIds is null) return query;
            var ids = access.EffectiveBranchIds.ToList();
            return query.Where(d => ids.Contains(d.BranchId));
        }

        public static IQueryable<Partner> InScope(this IQueryable<Partner> query, AccessContext access)
        {
            if (access.EffectiveBranchIds is null) return query;
            var ids = access.EffectiveBranchIds.ToList();
            return query.Where(p => ids.Contains(p.BranchId));
        }

        public static IQueryable<RequestWorkflow> InScope(this IQueryable<RequestWorkflow> query, AccessContext access)
        {
            if (access.EffectiveBranchIds is null) return query;
            var ids = access.EffectiveBranchIds.ToList();
            return query.Where(w => ids.Contains(w.BranchId));
        }

        public static IQueryable<RequestTypeDefaultDepartment> InScope(this IQueryable<RequestTypeDefaultDepartment> query, AccessContext access)
        {
            if (access.EffectiveBranchIds is null) return query;
            var ids = access.EffectiveBranchIds.ToList();
            return query.Where(r => ids.Contains(r.BranchId));
        }

        /// <summary>An engineer is in scope when any of their departments is (or their legacy department).</summary>
        public static IQueryable<Engineer> InScope(this IQueryable<Engineer> query, AccessContext access)
        {
            if (access.EffectiveBranchIds is null) return query;
            var ids = access.EffectiveBranchIds.ToList();
            return query.Where(e =>
                (e.Department != null && ids.Contains(e.Department.BranchId))
                || e.EngineerDepartments.Any(ed => ed.Department != null && ids.Contains(ed.Department.BranchId)));
        }

        /// <summary>A client is in scope when any of their projects is.</summary>
        public static IQueryable<Client> InScope(this IQueryable<Client> query, AccessContext access)
        {
            if (access.EffectiveBranchIds is null) return query;
            var ids = access.EffectiveBranchIds.ToList();
            return query.Where(c => c.ClientProjects.Any(cp =>
                cp.Project.BranchId != null && ids.Contains(cp.Project.BranchId.Value)));
        }
    }
}
