using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Shared.BusinessDtos.FinancialClearanceDto;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using Contracting.Shared.Common;
using ErrorOr;

namespace Contracting.Infrustructure.Inteface.business
{
    public interface IFinancialClearanceService
    {
        Task<ErrorOr<GetFinancialClearanceDto>> CreateAsync(CreateFinancialClearanceDto dto);
        Task<ErrorOr<GetFinancialClearanceDto>> UpdateAsync(UpdateFinancialClearanceDto dto);
        Task<ErrorOr<GenericResponse>> DeleteAsync(Guid id);
        Task<ErrorOr<GetFinancialClearanceDto>> GetByIdAsync(Guid id);
        /// <summary>Anonymous printable-report read — skips the CurrentUser visibility filter.</summary>
        Task<ErrorOr<GetFinancialClearanceDto>> GetByIdForPublicReportAsync(Guid id);
        Task<PaginatedList<GetFinancialClearanceDto>> GetAllAsync(FinancialClearanceFilterDto filter);
        Task<ErrorOr<GetFinancialClearanceDto>> TakeActionAsync(Guid id, FinancialClearanceActionDto dto);
        Task<ErrorOr<GetFinancialClearanceDto>> ReassignAsync(Guid id, ReassignFinancialClearanceDto dto);
        /// <summary>Where this clearance sits in its workflow, and what the caller may do.</summary>
        Task<ErrorOr<RequestWorkflowStateDto>> GetWorkflowStateAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>Per-line review state for the Cost Control / Finance review screen.</summary>
        Task<ErrorOr<LineItemReviewSummaryDto>> GetLineItemReviewContextAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>Applies a reviewer's cuts and exclusions to the lines.</summary>
        Task<ErrorOr<LineItemReviewSummaryDto>> ReviewLineItemsAsync(Guid id, ReviewLineItemsDto dto, CancellationToken cancellationToken = default);
    }
}
