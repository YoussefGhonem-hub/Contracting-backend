using Contracting.Shared.Common;
using Contracting.Shared.Dtos.MasterDtos.RequestWorkflowDtos;
using ErrorOr;

namespace Contracting.Infrustructure.Inteface
{
    /// <summary>
    /// Admin configuration of the stage workflows. Managed from the Angular admin area.
    /// </summary>
    public interface IRequestWorkflowService
    {
        Task<ErrorOr<GetRequestWorkflowDto>> CreateAsync(CreateRequestWorkflowDto dto, CancellationToken cancellationToken = default);

        /// <summary>
        /// Saves an edited workflow as a **new version**: the current version is deactivated and a
        /// fresh one is created with the submitted stages. Requests already in flight keep
        /// pointing at the version they started on, so they are unaffected.
        /// </summary>
        Task<ErrorOr<GetRequestWorkflowDto>> UpdateAsync(UpdateRequestWorkflowDto dto, CancellationToken cancellationToken = default);

        /// <summary>Deactivates a workflow. New requests stop picking it up; in-flight ones finish on it.</summary>
        Task<ErrorOr<GenericResponse>> DeactivateAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>Every workflow version configured for a branch, newest first.</summary>
        Task<ErrorOr<List<GetRequestWorkflowDto>>> GetAllForBranchAsync(Guid branchId, CancellationToken cancellationToken = default);

        /// <summary>The active version for a branch + request type, or a not-found error when none is configured.</summary>
        Task<ErrorOr<GetRequestWorkflowDto>> GetActiveAsync(Guid branchId, string requestType, CancellationToken cancellationToken = default);

        Task<ErrorOr<GetRequestWorkflowDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>How many requests are currently running this workflow version.</summary>
        Task<int> GetInFlightCountAsync(Guid workflowId, CancellationToken cancellationToken = default);
    }
}
