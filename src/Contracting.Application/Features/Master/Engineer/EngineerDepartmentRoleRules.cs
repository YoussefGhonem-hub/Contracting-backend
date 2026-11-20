using Contracting.Domain.Entities;
using Contracting.Shared.Constants;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;
using ErrorOr;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Contracting.Application.Features.Master.Engineer
{
    /// <summary>
    /// A user holds exactly one department role, and the same one in every department they
    /// belong to: either Team Leader (<see cref="RoleNames.Teamleadengineer"/>) or an employee
    /// role (<see cref="RoleNames.Siteengineer"/> / <see cref="RoleNames.Officeengineer"/>).
    ///
    /// Keeping the role uniform is what lets the request feed span all of a user's departments:
    /// visibility no longer depends on which department happens to be active on their token.
    /// </summary>
    public static class EngineerDepartmentRoleRules
    {
        /// <summary>
        /// Validates the department-role assignments about to be saved for an engineer.
        /// Returns the single role id they all share, or a validation error.
        /// </summary>
        public static async Task<ErrorOr<Guid?>> ValidateAsync(
            List<DepartmentRoleDto>? departmentRoles,
            List<Guid>? globalRoleIds,
            RoleManager<ApplicationRole> roleManager,
            CancellationToken cancellationToken)
        {
            if (departmentRoles is null || departmentRoles.Count == 0)
                return (Guid?)null;

            var duplicateDepartment = departmentRoles
                .GroupBy(dr => dr.DepartmentId)
                .FirstOrDefault(g => g.Count() > 1);
            if (duplicateDepartment is not null)
                return Error.Validation(
                    "Engineer.DuplicateDepartment",
                    "The same department is listed more than once for this user.");

            var distinctRoleIds = departmentRoles.Select(dr => dr.RoleId).Distinct().ToList();

            var roles = await roleManager.Roles
                .Where(r => distinctRoleIds.Contains(r.Id))
                .Select(r => new { r.Id, r.Name })
                .ToListAsync(cancellationToken);

            if (distinctRoleIds.Count > 1)
            {
                var names = roles.Select(r => r.Name).Where(n => n is not null).ToList();
                var found = names.Count > 0 ? string.Join(", ", names) : string.Join(", ", distinctRoleIds);
                return Error.Validation(
                    "Engineer.MixedDepartmentRoles",
                    $"A user must have the same role in every department. Conflicting roles were assigned: {found}.");
            }

            var roleId = distinctRoleIds[0];
            var role = roles.FirstOrDefault(r => r.Id == roleId);
            if (role is null)
                return Error.Validation("Engineer.RoleNotFound", "The selected department role does not exist.");

            if (!RoleNames.IsDepartmentRole(role.Name))
                return Error.Validation(
                    "Engineer.InvalidDepartmentRole",
                    $"'{role.Name}' cannot be assigned to a department. Use {string.Join(" or ", RoleNames.DepartmentRoles)}.");

            // The identity-level role list must agree with the department role, otherwise the
            // token would advertise a role the user does not actually hold in any department.
            var conflicting = await GetConflictingGlobalRoleAsync(globalRoleIds, roleId, roleManager, cancellationToken);
            if (conflicting is not null)
                return Error.Validation(
                    "Engineer.RoleMismatch",
                    $"The user's role '{conflicting}' does not match the role assigned to their departments ('{role.Name}'). Both must be the same.");

            return (Guid?)roleId;
        }

        /// <summary>
        /// Name of a department role in the identity-level role list that differs from
        /// <paramref name="departmentRoleId"/>, or null when they agree. Non-department roles
        /// (Admin, Accounts, …) are ignored — they can be held alongside a department role.
        /// </summary>
        private static async Task<string?> GetConflictingGlobalRoleAsync(
            List<Guid>? globalRoleIds,
            Guid departmentRoleId,
            RoleManager<ApplicationRole> roleManager,
            CancellationToken cancellationToken)
        {
            if (globalRoleIds is null || globalRoleIds.Count == 0)
                return null;

            var otherIds = globalRoleIds.Where(id => id != departmentRoleId).Distinct().ToList();
            if (otherIds.Count == 0)
                return null;

            var otherNames = await roleManager.Roles
                .Where(r => otherIds.Contains(r.Id))
                .Select(r => r.Name)
                .ToListAsync(cancellationToken);

            return otherNames.FirstOrDefault(RoleNames.IsDepartmentRole);
        }
    }
}
