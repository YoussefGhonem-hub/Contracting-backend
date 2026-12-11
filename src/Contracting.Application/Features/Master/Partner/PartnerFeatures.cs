using Contracting.Infrustructure.Inteface;
using Contracting.Shared.Common;
using Contracting.Shared.Dtos.MasterDtos.PartnerDtos;
using ErrorOr;
using FluentValidation;
using MediatR;

namespace Contracting.Application.Features.Master.Partner
{
    // Admin management of a branch's shareholder partners. Thin pass-through to IPartnerService,
    // which owns the rules. Grouped in one file to match RequestWorkflowFeatures next door.

    // ── Commands ─────────────────────────────────────────────────────────────

    public record CreatePartnerCommand(CreatePartnerDto Partner) : IRequest<ErrorOr<GetPartnerDto>>;

    public record UpdatePartnerCommand(UpdatePartnerDto Partner) : IRequest<ErrorOr<GetPartnerDto>>;

    public record DeletePartnerCommand(Guid Id) : IRequest<ErrorOr<GenericResponse>>;

    // ── Queries ──────────────────────────────────────────────────────────────

    public record GetPartnersForBranchQuery(Guid BranchId) : IRequest<ErrorOr<List<GetPartnerDto>>>;

    public record GetPartnerDropDownQuery(Guid BranchId) : IRequest<ErrorOr<List<GetDropDownPartnerDto>>>;

    public record GetPartnerByIdQuery(Guid Id) : IRequest<ErrorOr<GetPartnerDto>>;

    // ── Handlers ─────────────────────────────────────────────────────────────

    public class CreatePartnerHandler : IRequestHandler<CreatePartnerCommand, ErrorOr<GetPartnerDto>>
    {
        private readonly IPartnerService _service;
        public CreatePartnerHandler(IPartnerService service) => _service = service;

        public Task<ErrorOr<GetPartnerDto>> Handle(CreatePartnerCommand request, CancellationToken cancellationToken)
            => _service.CreateAsync(request.Partner, cancellationToken);
    }

    public class UpdatePartnerHandler : IRequestHandler<UpdatePartnerCommand, ErrorOr<GetPartnerDto>>
    {
        private readonly IPartnerService _service;
        public UpdatePartnerHandler(IPartnerService service) => _service = service;

        public Task<ErrorOr<GetPartnerDto>> Handle(UpdatePartnerCommand request, CancellationToken cancellationToken)
            => _service.UpdateAsync(request.Partner, cancellationToken);
    }

    public class DeletePartnerHandler : IRequestHandler<DeletePartnerCommand, ErrorOr<GenericResponse>>
    {
        private readonly IPartnerService _service;
        public DeletePartnerHandler(IPartnerService service) => _service = service;

        public Task<ErrorOr<GenericResponse>> Handle(DeletePartnerCommand request, CancellationToken cancellationToken)
            => _service.DeleteAsync(request.Id, cancellationToken);
    }

    public class GetPartnersForBranchHandler
        : IRequestHandler<GetPartnersForBranchQuery, ErrorOr<List<GetPartnerDto>>>
    {
        private readonly IPartnerService _service;
        public GetPartnersForBranchHandler(IPartnerService service) => _service = service;

        public Task<ErrorOr<List<GetPartnerDto>>> Handle(GetPartnersForBranchQuery request, CancellationToken cancellationToken)
            => _service.GetAllForBranchAsync(request.BranchId, cancellationToken);
    }

    public class GetPartnerDropDownHandler
        : IRequestHandler<GetPartnerDropDownQuery, ErrorOr<List<GetDropDownPartnerDto>>>
    {
        private readonly IPartnerService _service;
        public GetPartnerDropDownHandler(IPartnerService service) => _service = service;

        public Task<ErrorOr<List<GetDropDownPartnerDto>>> Handle(GetPartnerDropDownQuery request, CancellationToken cancellationToken)
            => _service.GetDropDownAsync(request.BranchId, cancellationToken);
    }

    public class GetPartnerByIdHandler : IRequestHandler<GetPartnerByIdQuery, ErrorOr<GetPartnerDto>>
    {
        private readonly IPartnerService _service;
        public GetPartnerByIdHandler(IPartnerService service) => _service = service;

        public Task<ErrorOr<GetPartnerDto>> Handle(GetPartnerByIdQuery request, CancellationToken cancellationToken)
            => _service.GetByIdAsync(request.Id, cancellationToken);
    }

    // ── Validators ───────────────────────────────────────────────────────────

    public class CreatePartnerValidator : AbstractValidator<CreatePartnerCommand>
    {
        public CreatePartnerValidator()
        {
            RuleFor(x => x.Partner.BranchId).NotEmpty().WithMessage("BranchId is required.");
            RuleFor(x => x.Partner.nameEn).MaximumLength(200);
            RuleFor(x => x.Partner.nameAr).MaximumLength(200);
            RuleFor(x => x.Partner.Code).MaximumLength(30);
        }
    }

    public class UpdatePartnerValidator : AbstractValidator<UpdatePartnerCommand>
    {
        public UpdatePartnerValidator()
        {
            RuleFor(x => x.Partner.Id).NotEmpty().WithMessage("Id is required.");
            RuleFor(x => x.Partner.nameEn).MaximumLength(200);
            RuleFor(x => x.Partner.nameAr).MaximumLength(200);
            RuleFor(x => x.Partner.Code).MaximumLength(30);
        }
    }
}
