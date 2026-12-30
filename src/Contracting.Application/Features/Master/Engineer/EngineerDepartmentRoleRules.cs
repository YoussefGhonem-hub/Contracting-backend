using Contracting.Domain.Entities;
using Contracting.Shared.Constants;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;
using ErrorOr;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Contracting.Application.Features.Master.Engineer
{
    /// <summary>
    /// A user holds one role per department: Team Leader (<see cref="RoleNames.Teamleadengineer"/>)
    /// or an employee role (<see cref="RoleNames.Siteengineer"/> / <see cref="RoleNames.Officeengineer"/>).
    ///
    /// Different departments may carry different roles when
    /// <see cref="AllowMixedDepartmentRolesKey"/> is on. The server handles mixed roles either way;
    /// the switch exists so that nobody is given them before the web and mobile releases that decide
    /// their buttons from the role in the request's own department are live.
    /// </summary>
    public static class EngineerDepartmentRoleRules
    {
        public const string AllowMixedDepartmentRolesKey = "AppSettings:AllowMixedDepartmentRoles";

        public static bool AllowsMixedDepartmentRoles(IConfiguration configuration)
            => bool.TryParse(configuration[AllowMixedDepartmentRolesKey], out var allowed) && allowed;

        /// <summary>
        /// Validates the department-role assignments about to be saved for an engineer and returns
        /// the identity-level roles to save with them: every department role they hold, plus the
        /// non-department roles (Admin, Accounts, …) that were requested.
        /// </summary>
        public static async Task<ErrorOr<List<Guid>>> ValidateAsync(
            List<DepartmentRoleDto>? departmentRoles,
            List<Guid>? globalRoleIds,
            bool allowMixedRoles,
            RoleManager<ApplicationRole> roleManager,
            CancellationToken cancellationToken)
        {
            var requestedRoleIds = (globalRoleIds ?? new List<Guid>()).Distinct().ToList();

            if (departmentRoles is null || departmentRoles.Count == 0)
                return requestedRoleIds;

            if (departmentRoles.GroupBy(dr => dr.DepartmentId).Any(g => g.Count() > 1))
                return Error.Validation(
                    "Engineer.DuplicateDepartment",
                    "The same department is listed more than once for this user.");

            var departmentRoleIds = departmentRoles.Select(dr => dr.RoleId).Distinct().ToList();

            var roles = await roleManager.Roles
                .Where(r => departmentRoleIds.Contains(r.Id) || requestedRoleIds.Contains(r.Id))
                .Select(r => new { r.Id, r.Name })
                .ToListAsync(cancellationToken);

            var held = roles.Where(r => departmentRoleIds.Contains(r.Id)).ToList();

            if (departmentRoleIds.Count > 1 && !allowMixedRoles)
            {
                var found = held.Count > 0
                    ? string.Join(", ", held.Select(r => r.Name))
                    : string.Join(", ", departmentRoleIds);
                return Error.Validation(
                    "Engineer.MixedDepartmentRoles",
                    $"A user must have the same role in every department. Conflicting roles were assigned: {found}.");
            }

            if (held.Count != departmentRoleIds.Count)
                return Error.Validation("Engineer.RoleNotFound", "The selected department role does not exist.");

            var invalid = held.FirstOrDefault(r => !RoleNames.IsDepartmentRole(r.Name));
            if (invalid is not null)
                return Error.Validation(
                    "Engineer.InvalidDepartmentRole",
                    $"'{invalid.Name}' cannot be assigned to a department. Use {string.Join(" or ", RoleNames.DepartmentRoles)}.");

            // The identity-level role list must agree with the department roles, otherwise the
            // token would advertise a role the user does not actually hold in any department.
            var conflicting = roles.FirstOrDefault(r =>
                !departmentRoleIds.Contains(r.Id) && RoleNames.IsDepartmentRole(r.Name));
            if (conflicting is not null)
                return Error.Validation(
                    "Engineer.RoleMismatch",
                    $"The user's role '{conflicting.Name}' does not match the role assigned to their departments ('{string.Join("', '", held.Select(r => r.Name))}'). Both must be the same.");

            return requestedRoleIds.Union(departmentRoleIds).ToList();
        }
    }
}
