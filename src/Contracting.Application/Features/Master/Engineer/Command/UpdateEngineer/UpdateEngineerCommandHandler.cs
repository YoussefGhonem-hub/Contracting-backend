using Contracting.Shared.Resources;
using Contracting.Domain.Entities;
using Contracting.Domain.Entities.master;
using Contracting.Infrustructure.Inteface;
using Contracting.Shared.Constants;
using ErrorOr;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;

namespace Contracting.Application.Features.Master.Engineer.Command.UpdateEngineer
{
    public class UpdateEngineerCommandHandler : IRequestHandler<UpdateEngineerCommand, ErrorOr<GetEngineerDto>>
    {
        private readonly IEngineerService _service;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<ApplicationRole> _roleManager;
        private readonly IStringLocalizer<SharedResources> _localizer;
        private readonly IPartnerService _partners;
        private readonly IConfiguration _configuration;

        public UpdateEngineerCommandHandler(IEngineerService service, UserManager<ApplicationUser> userManager, RoleManager<ApplicationRole> roleManager, IStringLocalizer<SharedResources> localizer, IPartnerService partners, IConfiguration configuration)
        {
            _service = service;
            _userManager = userManager;
            _roleManager = roleManager;
            _localizer = localizer;
            _partners = partners;
            _configuration = configuration;
        }

        public async Task<ErrorOr<GetEngineerDto>> Handle(UpdateEngineerCommand request, CancellationToken cancellationToken)
        {
            var rolesToSave = await EngineerDepartmentRoleRules.ValidateAsync(
                request.Engineer.DepartmentRoles,
                request.Engineer.Roles,
                EngineerDepartmentRoleRules.AllowsMixedDepartmentRoles(_configuration),
                _roleManager,
                cancellationToken);
            if (rolesToSave.IsError)
                return rolesToSave.Errors;

            // Only when changing department and engineer has Teamlead role, ensure department has no existing manager
            // (the global role only speaks for that department when no department row does; the rows are checked below)
            if (request.Engineer.ChangeDepartmentId.HasValue && request.Engineer.ChangeDepartmentId != Guid.Empty
                && request.Engineer.DepartmentRoles?.Any(d => d.DepartmentId == request.Engineer.ChangeDepartmentId) != true)
            {
                var teamleadRole = await _roleManager.Roles.FirstOrDefaultAsync(r => r.Name == RoleNames.Teamleadengineer, cancellationToken);

                if (teamleadRole != null && request.Engineer.Roles != null && request.Engineer.Roles.Contains(teamleadRole.Id))
                {
                    // Exclude the current engineer from the check to allow updating their own data
                    var hasManager = await _service.CheckDepartmentHaveManagerAsync(request.Engineer.ChangeDepartmentId.Value, request.Engineer.Id);
                    if (hasManager)
                        return Error.Validation("Department.ManagerExists", "The selected department already has a manager.");
                }
            }

            // Check TeamLead uniqueness per department in DepartmentRoles
            if (request.Engineer.DepartmentRoles != null && request.Engineer.DepartmentRoles.Any())
            {
                var teamleadRoleForDepts = await _roleManager.Roles.FirstOrDefaultAsync(r => r.Name == RoleNames.Teamleadengineer, cancellationToken);
                if (teamleadRoleForDepts != null)
                {
                    foreach (var dr in request.Engineer.DepartmentRoles.Where(d => d.RoleId == teamleadRoleForDepts.Id))
                    {
                        // Already leading it: nothing is being taken over, so other edits stay possible.
                        if (await _service.IsTeamLeadOfDepartmentAsync(request.Engineer.Id, dr.DepartmentId))
                            continue;

                        var hasManager = await _service.CheckDepartmentHaveManagerAsync(dr.DepartmentId, request.Engineer.Id);
                        if (hasManager)
                            return Error.Validation("Department.ManagerExists", $"Department already has a TeamLead.");
                    }
                }
            }

            // Validated against the department the engineer is being moved to when one is supplied,
            // and against the one they are already in otherwise — the service resolves the latter.
            var partnerError = await _partners.ValidateForDepartmentAsync(
                request.Engineer.PartnerId,
                request.Engineer.ChangeDepartmentId ?? await _service.GetEngineerDepartmentIdAsync(request.Engineer.Id),
                cancellationToken);
            if (partnerError is not null) return partnerError.Value;

            // Update the user details
            var userUpdateResult = await _service.UpdateUserAsync(request.Engineer.ApplicationUserId, request.Engineer);
            if (userUpdateResult is null)
                return Error.NotFound("Engineer not found.");

            // Update the engineer details
            var engineerUpdateResult = await _service.UpdateEngineerAsync(request.Engineer);
            if (engineerUpdateResult is null)
                return Error.NotFound("Engineer not found.");

            // Update the user roles
            await _service.UpdateUserRolesAsync(request.Engineer.ApplicationUserId, rolesToSave.Value);

            // Update department-role assignments if provided
            if (request.Engineer.DepartmentRoles != null)
            {
                await _service.ReplaceEngineerDepartmentsAsync(request.Engineer.Id, request.Engineer.DepartmentRoles);
            }

            return engineerUpdateResult;
        }
    }
}
