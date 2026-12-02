using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using ErrorOr;
using MediatR;

namespace Contracting.Application.Features.Business.TransferRequest.Query.GetWorkflowState
{
    /// <summary>
    /// Where the request sits in its configured workflow, and what the caller may do about it.
    /// Mirrors the engineer-request query of the same purpose so every request type answers the
    /// same shape.
    /// </summary>
    public record GetTransferRequestWorkflowStateQuery(Guid Id) : IRequest<ErrorOr<RequestWorkflowStateDto>>;

    public class GetTransferRequestWorkflowStateQueryHandler : IRequestHandler<GetTransferRequestWorkflowStateQuery, ErrorOr<RequestWorkflowStateDto>>
    {
        private readonly ITransferRequestService _service;
        public GetTransferRequestWorkflowStateQueryHandler(ITransferRequestService service) => _service = service;

        public Task<ErrorOr<RequestWorkflowStateDto>> Handle(GetTransferRequestWorkflowStateQuery request, CancellationToken cancellationToken)
            => _service.GetWorkflowStateAsync(request.Id, cancellationToken);
    }
}
