using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Shared.BusinessDtos.LaborAttendanceDto;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using Contracting.Shared.Common;
using ErrorOr;

namespace Contracting.Infrustructure.Inteface.business
{
    public interface ILaborAttendanceService
    {
        Task<ErrorOr<GetLaborAttendanceRequestDto>> CreateAsync(CreateLaborAttendanceRequestDto dto);
        Task<ErrorOr<GetLaborAttendanceRequestDto>> UpdateAsync(UpdateLaborAttendanceRequestDto dto);
        Task<ErrorOr<GenericResponse>> DeleteAsync(Guid id);
        Task<ErrorOr<GetLaborAttendanceRequestDto>> GetByIdAsync(Guid id);
        /// <summary>Anonymous printable-report read — skips the CurrentUser visibility filter.</summary>
        Task<ErrorOr<GetLaborAttendanceRequestDto>> GetByIdForPublicReportAsync(Guid id);
        Task<PaginatedList<GetLaborAttendanceRequestDto>> GetAllAsync(LaborAttendanceFilterDto filter);
        Task<ErrorOr<GetLaborAttendanceRequestDto>> TakeActionAsync(Guid id, LaborAttendanceActionDto dto);
        Task<ErrorOr<GetLaborAttendanceRequestDto>> ReassignAsync(Guid id, ReassignLaborAttendanceDto dto);
        /// <summary>Where this sheet sits in its workflow, and what the caller may do.</summary>
        Task<ErrorOr<RequestWorkflowStateDto>> GetWorkflowStateAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>Per-line review state for the Cost Control / Finance review screen.</summary>
        Task<ErrorOr<LineItemReviewSummaryDto>> GetLineItemReviewContextAsync(Guid id, CancellationToken cancellationToken = default);

        /// <summary>Applies a reviewer's cuts and exclusions to the lines.</summary>
        Task<ErrorOr<LineItemReviewSummaryDto>> ReviewLineItemsAsync(Guid id, ReviewLineItemsDto dto, CancellationToken cancellationToken = default);
    }
}
