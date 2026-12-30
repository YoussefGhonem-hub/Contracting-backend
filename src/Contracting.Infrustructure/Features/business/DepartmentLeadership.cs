using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.Constants;
using Microsoft.EntityFrameworkCore;

namespace Contracting.Infrustructure.Features.business;

/// <summary>
/// The single definition of who leads which department.
///
/// A role belongs to a department, not to a person: the same engineer can be a Team Leader in one
/// department and a Site/Office engineer in another. The EngineerDepartments row decides, and the
/// identity-level role (<c>UserRoles</c>) only says the user holds that role <i>somewhere</i>.
///
/// Engineers that predate EngineerDepartments have no row, just Engineers.DepartmentId plus the
/// identity role. They are still honoured, but only where no row can answer: without that limit
/// an engineer who leads department A would also count as the leader of department B, where they
/// are an ordinary member, whenever B happened to be their active department.
/// </summary>
public static class DepartmentLeadership
{
    /// <summary>Department team leaders known only through the legacy column + identity role.</summary>
    private static IQueryable<Engineer> LegacyTeamLeads(ApplicationDbContext db)
        => from engineer in db.Engineers
           join userRole in db.UserRoles on engineer.ApplicationUserId equals userRole.UserId
           join role in db.Roles on userRole.RoleId equals role.Id
           where role.Name == RoleNames.Teamleadengineer
                 && engineer.DepartmentId != null
                 && !engineer.IsDeleted
                 && !db.EngineerDepartments.Any(ed =>
                        ed.EngineerId == engineer.Id
                        && (ed.DepartmentId == engineer.DepartmentId
                            || ed.Role!.Name == RoleNames.Teamleadengineer))
           select engineer;

    /// <summary>
    /// Team-leader rows. A soft-deleted engineer cannot sign in, and their rows outlive them, so
    /// they are excluded: the department would look led while nobody could act on its requests.
    /// </summary>
    private static IQueryable<EngineerDepartment> TeamLeadRows(ApplicationDbContext db)
        => db.EngineerDepartments.Where(ed =>
            ed.Engineer != null && !ed.Engineer.IsDeleted
            && ed.Role != null && ed.Role.Name == RoleNames.Teamleadengineer);

    /// <summary>Departments this engineer leads.</summary>
    public static async Task<List<Guid>> GetLedDepartmentIdsAsync(
        this ApplicationDbContext db, Guid engineerId, CancellationToken cancellationToken = default)
    {
        var led = await TeamLeadRows(db)
            .Where(ed => ed.EngineerId == engineerId)
            .Select(ed => ed.DepartmentId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (led.Count > 0) return led;

        return await LegacyTeamLeads(db)
            .Where(e => e.Id == engineerId)
            .Select(e => e.DepartmentId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    /// <summary>Every department this engineer belongs to, whatever their role there.</summary>
    public static async Task<List<Guid>> GetBelongingDepartmentIdsAsync(
        this ApplicationDbContext db, Guid engineerId, CancellationToken cancellationToken = default)
    {
        var viaRows = await db.EngineerDepartments
            .Where(ed => ed.EngineerId == engineerId)
            .Select(ed => ed.DepartmentId)
            .ToListAsync(cancellationToken);

        var active = await db.Engineers
            .Where(e => e.Id == engineerId && e.DepartmentId != null)
            .Select(e => e.DepartmentId!.Value)
            .ToListAsync(cancellationToken);

        return viaRows.Union(active).ToList();
    }

    /// <summary>Is this engineer the team leader of this department?</summary>
    public static async Task<bool> IsTeamLeadOfDepartmentAsync(
        this ApplicationDbContext db, Guid engineerId, Guid departmentId, CancellationToken cancellationToken = default)
        => await TeamLeadRows(db)
               .AnyAsync(ed => ed.EngineerId == engineerId && ed.DepartmentId == departmentId, cancellationToken)
        || await LegacyTeamLeads(db)
               .AnyAsync(e => e.Id == engineerId && e.DepartmentId == departmentId, cancellationToken);

    /// <summary>
    /// Does the department have a team leader who could actually act?
    /// <paramref name="excludeEngineerId"/> asks about anyone else.
    /// </summary>
    public static async Task<bool> HasTeamLeadAsync(
        this ApplicationDbContext db, Guid departmentId, Guid? excludeEngineerId = null, CancellationToken cancellationToken = default)
        => await TeamLeadRows(db)
               .AnyAsync(ed => ed.DepartmentId == departmentId
                            && (excludeEngineerId == null || ed.EngineerId != excludeEngineerId), cancellationToken)
        || await LegacyTeamLeads(db)
               .AnyAsync(e => e.DepartmentId == departmentId
                           && (excludeEngineerId == null || e.Id != excludeEngineerId), cancellationToken);

    /// <summary>Which of these departments have a team leader: the bulk form of <see cref="HasTeamLeadAsync"/>.</summary>
    public static async Task<List<Guid>> FilterDepartmentsWithTeamLeadAsync(
        this ApplicationDbContext db, IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken = default)
    {
        if (departmentIds is null || departmentIds.Count == 0) return new List<Guid>();

        var ids = departmentIds.Distinct().ToList();

        var viaRows = await TeamLeadRows(db)
            .Where(ed => ids.Contains(ed.DepartmentId))
            .Select(ed => ed.DepartmentId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var viaLegacy = await LegacyTeamLeads(db)
            .Where(e => ids.Contains(e.DepartmentId!.Value))
            .Select(e => e.DepartmentId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

        return viaRows.Union(viaLegacy).ToList();
    }

    /// <summary>User accounts of the department's team leaders, for notifications.</summary>
    public static async Task<List<Guid>> GetTeamLeadUserIdsAsync(
        this ApplicationDbContext db, Guid departmentId, CancellationToken cancellationToken = default)
    {
        var viaRows = await TeamLeadRows(db)
            .Where(ed => ed.DepartmentId == departmentId)
            .Select(ed => ed.Engineer!.ApplicationUserId)
            .ToListAsync(cancellationToken);

        var userIds = viaRows.Count > 0
            ? viaRows
            : await LegacyTeamLeads(db)
                .Where(e => e.DepartmentId == departmentId)
                .Select(e => e.ApplicationUserId)
                .ToListAsync(cancellationToken);

        return userIds.Where(id => id != Guid.Empty).Distinct().ToList();
    }

    /// <summary>
    /// Role the user holds in this one department, or null when they do not belong to it. This,
    /// and not the token's role list, is what decides which actions a client may offer on a request.
    /// </summary>
    public static async Task<string?> GetRoleInDepartmentAsync(
        this ApplicationDbContext db, string? applicationUserId, Guid? departmentId, CancellationToken cancellationToken = default)
    {
        if (departmentId is null || !Guid.TryParse(applicationUserId, out var userId)) return null;

        var engineer = await db.Engineers.AsNoTracking()
            .Where(e => e.ApplicationUserId == userId)
            .Select(e => new { e.Id, e.DepartmentId })
            .FirstOrDefaultAsync(cancellationToken);
        if (engineer is null) return null;

        var roleName = await db.EngineerDepartments
            .Where(ed => ed.EngineerId == engineer.Id && ed.DepartmentId == departmentId)
            .Select(ed => ed.Role!.Name)
            .FirstOrDefaultAsync(cancellationToken);
        if (roleName is not null) return roleName;

        return engineer.DepartmentId == departmentId
            ? await db.GetLegacyActiveDepartmentRoleAsync(engineer.Id, cancellationToken)
            : null;
    }

    /// <summary>
    /// Role in the active department of an engineer who has no EngineerDepartments row for it.
    /// </summary>
    public static async Task<string?> GetLegacyActiveDepartmentRoleAsync(
        this ApplicationDbContext db, Guid engineerId, CancellationToken cancellationToken = default)
    {
        if (await LegacyTeamLeads(db).AnyAsync(e => e.Id == engineerId, cancellationToken))
            return RoleNames.Teamleadengineer;

        return await (from engineer in db.Engineers
                      join userRole in db.UserRoles on engineer.ApplicationUserId equals userRole.UserId
                      join role in db.Roles on userRole.RoleId equals role.Id
                      where engineer.Id == engineerId
                            && (role.Name == RoleNames.Officeengineer || role.Name == RoleNames.Siteengineer)
                      orderby role.Name
                      select role.Name)
                     .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Every engineer who belongs to one of <paramref name="ledDepartmentIds"/>, i.e. the team a
    /// Team Leader is responsible for.
    ///
    /// This exists because a request's <c>DepartmentId</c> is the department it was raised **to**,
    /// not the one it came **from**. For most team leads the two coincide, so their department's
    /// work lands in their queue naturally. For a Site team lead it never does: their site
    /// engineers raise requests to Procurement, Finance and so on, so without this the lead could
    /// not see any of their own team's work. Matching on the raiser closes that gap.
    /// </summary>
    public static async Task<List<Guid>> GetTeamMemberIdsAsync(
        this ApplicationDbContext db, IReadOnlyCollection<Guid> ledDepartmentIds, Guid selfEngineerId, CancellationToken cancellationToken = default)
    {
        if (ledDepartmentIds.Count == 0) return new List<Guid>();

        var viaRows = await db.EngineerDepartments
            .Where(ed => ledDepartmentIds.Contains(ed.DepartmentId))
            .Select(ed => ed.EngineerId)
            .Distinct()
            .ToListAsync(cancellationToken);

        // Engineers that predate EngineerDepartments carry a single department column instead.
        var viaLegacy = await db.Engineers
            .Where(e => e.DepartmentId.HasValue
                     && ledDepartmentIds.Contains(e.DepartmentId.Value)
                     && !e.IsDeleted)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);

        return viaRows
            .Union(viaLegacy)
            .Where(id => id != selfEngineerId)   // the lead's own requests are already covered
            .ToList();
    }

    /// <summary>
    /// What an engineer may see, decided department by department, so that leading one department
    /// and being an ordinary member of another are both in scope at the same time.
    /// Requests the engineer raised or is assigned to are always visible on top of this.
    /// </summary>
    public static async Task<DepartmentVisibilityScope> GetDepartmentVisibilityScopeAsync(
        this ApplicationDbContext db, Guid engineerId, CancellationToken cancellationToken = default)
    {
        var led = await db.GetLedDepartmentIdsAsync(engineerId, cancellationToken);
        var member = (await db.GetBelongingDepartmentIdsAsync(engineerId, cancellationToken)).Except(led).ToList();
        var memberWithLead = await db.FilterDepartmentsWithTeamLeadAsync(member, cancellationToken);

        return new DepartmentVisibilityScope(
            led,
            member.Except(memberWithLead).ToList(),
            await db.GetTeamMemberIdsAsync(led, engineerId, cancellationToken));
    }
}

/// <param name="LedDepartmentIds">Departments the engineer leads: everything in them is visible.</param>
/// <param name="LeaderlessDepartmentIds">
/// Departments they are a member of that nobody leads: unassigned requests are visible to every
/// member so somebody can pick them up.
/// </param>
/// <param name="TeamMemberIds">Engineers of the led departments: what they raise is visible wherever it goes.</param>
public sealed record DepartmentVisibilityScope(
    List<Guid> LedDepartmentIds,
    List<Guid> LeaderlessDepartmentIds,
    List<Guid> TeamMemberIds);
