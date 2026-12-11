using Contracting.Shared.Common;
using Contracting.Shared.Dtos.MasterDtos.PartnerDtos;
using ErrorOr;

namespace Contracting.Infrustructure.Inteface
{
    /// <summary>
    /// Admin management of a branch's shareholder partners. Managed from the Angular admin area;
    /// the mobile app only ever reads the dropdown, when it reads anything at all.
    /// </summary>
    public interface IPartnerService
    {
        Task<ErrorOr<GetPartnerDto>> CreateAsync(CreatePartnerDto dto, CancellationToken cancellationToken = default);

        Task<ErrorOr<GetPartnerDto>> UpdateAsync(UpdatePartnerDto dto, CancellationToken cancellationToken = default);

        /// <summary>
        /// Soft-deletes a partner. Refused while employees still point at it, because removing it
        /// under them would silently re-route their requests to stage fallbacks. Retire it with
        /// <see cref="UpdateAsync"/> (<c>IsActive = false</c>) instead when that is what is wanted.
        /// </summary>
        Task<ErrorOr<GenericResponse>> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

        Task<ErrorOr<List<GetPartnerDto>>> GetAllForBranchAsync(Guid branchId, CancellationToken cancellationToken = default);

        /// <summary>Active partners of a branch, for the engineer form and the stage routing picker.</summary>
        Task<ErrorOr<List<GetDropDownPartnerDto>>> GetDropDownAsync(Guid branchId, CancellationToken cancellationToken = default);

        Task<ErrorOr<GetPartnerDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>
        /// Checks that an employee may be assigned to <paramref name="partnerId"/> given the
        /// department they sit in: the partner must exist, still be active, and be a shareholder in
        /// the same branch as that department. Returns null when there is nothing wrong — including
        /// when <paramref name="partnerId"/> is null, which is the normal state for a branch that
        /// is not run by partners.
        ///
        /// Exposed because the engineer create/update handlers need it before they create an
        /// identity user, so a bad partner fails the request instead of leaving an orphan account
        /// behind.
        /// </summary>
        Task<Error?> ValidateForDepartmentAsync(
            Guid? partnerId, Guid? departmentId, CancellationToken cancellationToken = default);
    }
}
