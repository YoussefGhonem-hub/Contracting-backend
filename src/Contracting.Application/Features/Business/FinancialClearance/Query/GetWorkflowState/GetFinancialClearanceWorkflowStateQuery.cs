using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using ErrorOr;
using MediatR;

namespace Contracting.Application.Features.Business.FinancialClearance.Query.GetWorkflowState
{
    /// <summary>
    /// Where the request sits in its configured workflow, and what the caller may do about it.
    /// Mirrors the engineer-request query of the same purpose so every request type answers the
    /// same shape.
    /// </summary>
    public record GetFinancialClearanceWorkflowStateQuery(Guid Id) : IRequest<ErrorOr<RequestWorkflowStateDto>>;

    public class GetFinancialClearanceWorkflowStateQueryHandler : IRequestHandler<GetFinancialClearanceWorkflowStateQuery, ErrorOr<RequestWorkflowStateDto>>
    {
        private readonly IFinancialClearanceService _service;
        public GetFinancialClearanceWorkflowStateQueryHandler(IFinancialClearanceService service) => _service = service;

        public Task<ErrorOr<RequestWorkflowStateDto>> Handle(GetFinancialClearanceWorkflowStateQuery request, CancellationToken cancellationToken)
            => _service.GetWorkflowStateAsync(request.Id, cancellationToken);
    }
}
