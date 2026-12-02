using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.BusinessDtos.TransferRequestDto;
using ErrorOr;
using MediatR;

namespace Contracting.Application.Features.Business.TransferRequest.Command.ReassignTransferRequest
{
    /// <summary>
    /// Assigns a transfer request to an engineer, or hands it to a different one. Mirrors the
    /// reassign commands of the other request types so every type is handled the same way.
    /// </summary>
    public record ReassignTransferRequestCommand(Guid Id, ReassignTransferRequestDto Dto)
        : IRequest<ErrorOr<GetTransferRequestDto>>;

    public class ReassignTransferRequestCommandHandler
        : IRequestHandler<ReassignTransferRequestCommand, ErrorOr<GetTransferRequestDto>>
    {
        private readonly ITransferRequestService _service;
        public ReassignTransferRequestCommandHandler(ITransferRequestService service) => _service = service;

        public Task<ErrorOr<GetTransferRequestDto>> Handle(
            ReassignTransferRequestCommand request, CancellationToken cancellationToken)
            => _service.ReassignAsync(request.Id, request.Dto);
    }
}
