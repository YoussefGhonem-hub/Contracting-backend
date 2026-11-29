using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.Common;
using Contracting.Shared.CurrentUser;
using ErrorOr;
using MediatR;

namespace Contracting.Application.Features.Business.EngineerRequest.Command.ReassignEngineerRequest
{
    public class ReassignEngineerRequestCommandHandler : IRequestHandler<ReassignEngineerRequestCommand, ErrorOr<GenericResponse>>
    {
        private readonly IEngineerRequestService _service;

        public ReassignEngineerRequestCommandHandler(IEngineerRequestService service)
        {
            _service = service;
        }

        public async Task<ErrorOr<GenericResponse>> Handle(ReassignEngineerRequestCommand request, CancellationToken cancellationToken)
        {
            if (!Guid.TryParse(CurrentUser.UserId, out var userId))
                return Error.Unauthorized("Auth.Unauthorized", "You are not signed in.");

            // The service now returns typed errors, so they pass straight through and the caller
            // sees 400 / 403 / 404 with the real reason. This used to wrap every refusal in
            // Error.Failure(message) — which puts the message in the error *code* slot and maps
            // to HTTP 500, so an ordinary "you are not the team lead" surfaced as a server error
            // with its explanation thrown away.
            return await _service.ReassignEngineerRequestAsync(request.RequestId, userId, request.Dto);
        }
    }
}
