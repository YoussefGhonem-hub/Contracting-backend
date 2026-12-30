using Contracting.Domain.Entities;
using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Shared.Common;
using Contracting.Shared.Dtos;
using Contracting.Shared.Dtos.MasterDtos.EngineerDto;
using ErrorOr;

namespace Contracting.Infrustructure.Inteface
{
    public interface IEngineerService
    {
        // Create a new engineer
        Task<GetEngineerDto> CreateEngineerAsync(CreateEngineerDto dto, Guid UserId);

        // Update an existing engineer
        Task<GetEngineerDto> UpdateEngineerAsync(UpdateEngineerDto dto);

        // Delete an engineer by Id
        Task<GenericResponse> DeleteEngineerAsync(Guid engineerId);

        // Get a list of engineers (optionally paginated)
        Task<PaginatedList<GetEngineerDto>> GetEngineerListAsync(Guid DepartmentId, BaseFilterDto filter, string? name = null, string? email = null);

        // Get all engineers (optionally paginated)
        Task<PaginatedList<GetEngineerDto>> GetAllEngineersAsync(BaseFilterDto filter);

        // Get a single engineer by Id
        Task<GetEngineerDto> GetEngineerByIdAsync(Guid engineerId);

        // Get a dropdown list of engineers (id and name only)
        Task<List<GetEngineerDropDownDto>> GetEngineerDropdownAsync(Guid departmentId);
        Task<List<GetEngineerProjectDto>> GetEngineerProjectsAsync(Guid engineerId, Guid? branchId = null);
        Task<bool> CheckDepartmentHaveManagerAsync(Guid departmentId, Guid? excludeEngineerId = null);
        Task<bool> IsTeamLeadOfDepartmentAsync(Guid engineerId, Guid departmentId);

        /// <summary>
        /// The engineer's current department, or null when they have none. Used when validating a
        /// partner assignment on an update that is not also changing department, so the branch can
        /// still be checked.
        /// </summary>
        Task<Guid?> GetEngineerDepartmentIdAsync(Guid engineerId, CancellationToken cancellationToken = default);
        Task UpdateUserRolesAsync(Guid userId, List<Guid> roleIds);
        Task<ApplicationUser> UpdateUserAsync(Guid userId, UpdateEngineerDto dto);

        // Multi-department support
        Task ReplaceEngineerDepartmentsAsync(Guid engineerId, List<DepartmentRoleDto> departmentRoles);
        Task<List<EngineerDepartmentRoleDto>> GetEngineerDepartmentsAsync(Guid engineerId);
        Task SwitchActiveDepartmentAsync(Guid engineerId, Guid departmentId);
        Task<GenericResponse> DeleteEngineerDepartmentAsync(Guid engineerId, Guid departmentId);

        // Project feature permissions
        Task<ErrorOr<GetEngineerProjectDto>> UpdateEngineerProjectFeaturesAsync(Guid engineerId, Guid projectId, List<string> features);
    }
}
