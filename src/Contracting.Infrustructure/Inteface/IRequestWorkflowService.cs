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

        /// <summary>
        /// The active **branch default** for a branch + request type, or a not-found error when
        /// none is configured. To ask what a particular department will actually run — which may
        /// be its own workflow instead of this one — use <see cref="ResolveAsync"/>.
        /// </summary>
        Task<ErrorOr<GetRequestWorkflowDto>> GetActiveAsync(Guid branchId, string requestType, CancellationToken cancellationToken = default);

        /// <summary>
        /// Which workflow a request addressed to <paramref name="departmentId"/> would run, and
        /// why: the department's own workflow, the branch default, or none. Resolved by the same
        /// rule the engine applies when a request is created, so the config screen's answer and
        /// the real behaviour cannot drift apart.
        /// </summary>
        Task<ErrorOr<ResolvedRequestWorkflowDto>> ResolveAsync(Guid departmentId, string requestType, CancellationToken cancellationToken = default);

        Task<ErrorOr<GetRequestWorkflowDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>How many requests are currently running this workflow version.</summary>
        Task<int> GetInFlightCountAsync(Guid workflowId, CancellationToken cancellationToken = default);
    }
}
