using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.BusinessDtos.EngineerRequestDto;
using ErrorOr;
using MediatR;

namespace Contracting.Application.Features.Business.EngineerRequest.Query.GetMyDepartments
{
    public class GetMyDepartmentsHandler : IRequestHandler<GetMyDepartmentsQuery, ErrorOr<List<MyDepartmentDto>>>
    {
        private readonly IEngineerRequestService _service;

        public GetMyDepartmentsHandler(IEngineerRequestService service)
        {
            _service = service;
        }

        public async Task<ErrorOr<List<MyDepartmentDto>>> Handle(GetMyDepartmentsQuery request, CancellationToken cancellationToken)
        {
            return await _service.GetMyDepartmentsAsync(cancellationToken);
        }
    }
}
