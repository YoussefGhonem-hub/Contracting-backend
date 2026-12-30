using Contracting.Domain.Entities;
using Contracting.Infrustructure.Persistence;
using Contracting.Shared.Constants;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Contracting.Application.Features.Users.Commands;

/// <summary>
/// Keeps the identity roles (what the token carries) equal to the union of the roles the engineer
/// holds across their departments.
///
/// The token's roles open pages and create actions ("a site engineer somewhere may raise a
/// request"). They never grant power over a particular request: that is always decided by the role
/// held in the request's own department.
/// </summary>
public static class DepartmentRoleSync
{
    public static async Task SyncAsync(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext db,
        ApplicationUser user,
        Guid engineerId,
        CancellationToken cancellationToken)
    {
        var held = (await db.EngineerDepartments
                .Where(ed => ed.EngineerId == engineerId)
                .Select(ed => ed.Role!.Name)
                .Distinct()
                .ToListAsync(cancellationToken))
            .Where(RoleNames.IsDepartmentRole)
            .Select(name => name!)
            .ToList();

        // No department rows: a legacy account whose identity role is all there is.
        if (held.Count == 0) return;

        var current = await userManager.GetRolesAsync(user);

        var stale = current
            .Where(name => RoleNames.IsDepartmentRole(name) && !held.Contains(name, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (stale.Count > 0)
            await userManager.RemoveFromRolesAsync(user, stale);

        var missing = held.Where(name => !current.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
        if (missing.Count > 0)
            await userManager.AddToRolesAsync(user, missing);
    }
}
