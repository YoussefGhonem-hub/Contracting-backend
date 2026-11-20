using Contracting.Shared.BusinessDtos.EngineerRequestDto;
using ErrorOr;
using MediatR;

namespace Contracting.Application.Features.Business.EngineerRequest.Query.GetMyDepartments
{
    public record GetMyDepartmentsQuery() : IRequest<ErrorOr<List<MyDepartmentDto>>>;
}
