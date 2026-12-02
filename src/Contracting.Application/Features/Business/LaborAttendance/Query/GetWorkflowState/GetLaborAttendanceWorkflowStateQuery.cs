using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using ErrorOr;
using MediatR;

namespace Contracting.Application.Features.Business.LaborAttendance.Query.GetWorkflowState
{
    /// <summary>
    /// Where the request sits in its configured workflow, and what the caller may do about it.
    /// Mirrors the engineer-request query of the same purpose so every request type answers the
    /// same shape.
    /// </summary>
    public record GetLaborAttendanceWorkflowStateQuery(Guid Id) : IRequest<ErrorOr<RequestWorkflowStateDto>>;

    public class GetLaborAttendanceWorkflowStateQueryHandler : IRequestHandler<GetLaborAttendanceWorkflowStateQuery, ErrorOr<RequestWorkflowStateDto>>
    {
        private readonly ILaborAttendanceService _service;
        public GetLaborAttendanceWorkflowStateQueryHandler(ILaborAttendanceService service) => _service = service;

        public Task<ErrorOr<RequestWorkflowStateDto>> Handle(GetLaborAttendanceWorkflowStateQuery request, CancellationToken cancellationToken)
            => _service.GetWorkflowStateAsync(request.Id, cancellationToken);
    }
}
