using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Shared.BusinessDtos.TransferRequestDto;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using Contracting.Shared.Common;
using ErrorOr;

namespace Contracting.Infrustructure.Inteface.business
{
    public interface ITransferRequestService
    {
        Task<ErrorOr<GetTransferRequestDto>> CreateAsync(CreateTransferRequestDto dto);
        Task<ErrorOr<GetTransferRequestDto>> UpdateAsync(UpdateTransferRequestDto dto);
        Task<ErrorOr<GenericResponse>> DeleteAsync(Guid id);
        Task<ErrorOr<GetTransferRequestDto>> GetByIdAsync(Guid id);
        Task<PaginatedList<GetTransferRequestDto>> GetAllAsync(TransferRequestFilterDto filter);
        Task<ErrorOr<GetTransferRequestDto>> TakeActionAsync(Guid id, TransferRequestActionDto dto);
        /// <summary>Where this transfer sits in its workflow, and what the caller may do.</summary>
        Task<ErrorOr<RequestWorkflowStateDto>> GetWorkflowStateAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>Per-line review state for the Cost Control / Finance review screen.</summary>
        Task<ErrorOr<LineItemReviewSummaryDto>> GetLineItemReviewContextAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>Applies a reviewer's cuts and exclusions to the lines.</summary>
        Task<ErrorOr<LineItemReviewSummaryDto>> ReviewLineItemsAsync(Guid id, ReviewLineItemsDto dto, CancellationToken cancellationToken = default);

        /// <summary>Assigns the request to an engineer, or hands it to a different one.</summary>
        Task<ErrorOr<GetTransferRequestDto>> ReassignAsync(Guid id, ReassignTransferRequestDto dto);
    }
}
