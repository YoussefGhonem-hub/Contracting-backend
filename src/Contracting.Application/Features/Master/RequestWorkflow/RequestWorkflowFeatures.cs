using Contracting.Infrustructure.Inteface;
using Contracting.Shared.Common;
using Contracting.Shared.Constants;
using Contracting.Shared.Dtos.MasterDtos.RequestWorkflowDtos;
using ErrorOr;
using FluentValidation;
using MediatR;

namespace Contracting.Application.Features.Master.RequestWorkflow
{
    // Admin configuration of the stage workflows. Thin pass-through to IRequestWorkflowService,
    // which owns the rules (versioning, stage validation). Grouped in one file because each
    // handler is a single call — splitting them across a dozen files would hide that.

    // ── Commands ─────────────────────────────────────────────────────────────

    public record CreateRequestWorkflowCommand(CreateRequestWorkflowDto Workflow)
        : IRequest<ErrorOr<GetRequestWorkflowDto>>;

    public record UpdateRequestWorkflowCommand(UpdateRequestWorkflowDto Workflow)
        : IRequest<ErrorOr<GetRequestWorkflowDto>>;

    public record DeactivateRequestWorkflowCommand(Guid Id)
        : IRequest<ErrorOr<GenericResponse>>;

    // ── Queries ──────────────────────────────────────────────────────────────

    public record GetRequestWorkflowsForBranchQuery(Guid BranchId)
        : IRequest<ErrorOr<List<GetRequestWorkflowDto>>>;

    public record GetActiveRequestWorkflowQuery(Guid BranchId, string RequestType)
        : IRequest<ErrorOr<GetRequestWorkflowDto>>;

    public record GetRequestWorkflowByIdQuery(Guid Id)
        : IRequest<ErrorOr<GetRequestWorkflowDto>>;

    /// <summary>Which workflow a request addressed to this department would actually run.</summary>
    public record ResolveRequestWorkflowQuery(Guid DepartmentId, string RequestType)
        : IRequest<ErrorOr<ResolvedRequestWorkflowDto>>;

    // ── Handlers ─────────────────────────────────────────────────────────────

    public class CreateRequestWorkflowHandler
        : IRequestHandler<CreateRequestWorkflowCommand, ErrorOr<GetRequestWorkflowDto>>
    {
        private readonly IRequestWorkflowService _service;
        public CreateRequestWorkflowHandler(IRequestWorkflowService service) => _service = service;

        public Task<ErrorOr<GetRequestWorkflowDto>> Handle(CreateRequestWorkflowCommand request, CancellationToken cancellationToken)
            => _service.CreateAsync(request.Workflow, cancellationToken);
    }

    public class UpdateRequestWorkflowHandler
        : IRequestHandler<UpdateRequestWorkflowCommand, ErrorOr<GetRequestWorkflowDto>>
    {
        private readonly IRequestWorkflowService _service;
        public UpdateRequestWorkflowHandler(IRequestWorkflowService service) => _service = service;

        public Task<ErrorOr<GetRequestWorkflowDto>> Handle(UpdateRequestWorkflowCommand request, CancellationToken cancellationToken)
            => _service.UpdateAsync(request.Workflow, cancellationToken);
    }

    public class DeactivateRequestWorkflowHandler
        : IRequestHandler<DeactivateRequestWorkflowCommand, ErrorOr<GenericResponse>>
    {
        private readonly IRequestWorkflowService _service;
        public DeactivateRequestWorkflowHandler(IRequestWorkflowService service) => _service = service;

        public Task<ErrorOr<GenericResponse>> Handle(DeactivateRequestWorkflowCommand request, CancellationToken cancellationToken)
            => _service.DeactivateAsync(request.Id, cancellationToken);
    }

    public class GetRequestWorkflowsForBranchHandler
        : IRequestHandler<GetRequestWorkflowsForBranchQuery, ErrorOr<List<GetRequestWorkflowDto>>>
    {
        private readonly IRequestWorkflowService _service;
        public GetRequestWorkflowsForBranchHandler(IRequestWorkflowService service) => _service = service;

        public Task<ErrorOr<List<GetRequestWorkflowDto>>> Handle(GetRequestWorkflowsForBranchQuery request, CancellationToken cancellationToken)
            => _service.GetAllForBranchAsync(request.BranchId, cancellationToken);
    }

    public class GetActiveRequestWorkflowHandler
        : IRequestHandler<GetActiveRequestWorkflowQuery, ErrorOr<GetRequestWorkflowDto>>
    {
        private readonly IRequestWorkflowService _service;
        public GetActiveRequestWorkflowHandler(IRequestWorkflowService service) => _service = service;

        public Task<ErrorOr<GetRequestWorkflowDto>> Handle(GetActiveRequestWorkflowQuery request, CancellationToken cancellationToken)
            => _service.GetActiveAsync(request.BranchId, request.RequestType, cancellationToken);
    }

    public class GetRequestWorkflowByIdHandler
        : IRequestHandler<GetRequestWorkflowByIdQuery, ErrorOr<GetRequestWorkflowDto>>
    {
        private readonly IRequestWorkflowService _service;
        public GetRequestWorkflowByIdHandler(IRequestWorkflowService service) => _service = service;

        public Task<ErrorOr<GetRequestWorkflowDto>> Handle(GetRequestWorkflowByIdQuery request, CancellationToken cancellationToken)
            => _service.GetByIdAsync(request.Id, cancellationToken);
    }

    public class ResolveRequestWorkflowHandler
        : IRequestHandler<ResolveRequestWorkflowQuery, ErrorOr<ResolvedRequestWorkflowDto>>
    {
        private readonly IRequestWorkflowService _service;
        public ResolveRequestWorkflowHandler(IRequestWorkflowService service) => _service = service;

        public Task<ErrorOr<ResolvedRequestWorkflowDto>> Handle(ResolveRequestWorkflowQuery request, CancellationToken cancellationToken)
            => _service.ResolveAsync(request.DepartmentId, request.RequestType, cancellationToken);
    }

    // ── Validators ───────────────────────────────────────────────────────────
    // Shape only. Cross-entity rules (sequence contiguity, one final stage, departments and
    // statuses exist) live in the service so they are enforced on every path.

    public class CreateRequestWorkflowValidator : AbstractValidator<CreateRequestWorkflowCommand>
    {
        public CreateRequestWorkflowValidator()
        {
            RuleFor(x => x.Workflow.BranchId).NotEmpty().WithMessage("BranchId is required.");

            RuleFor(x => x.Workflow.RequestType)
                .NotEmpty().WithMessage("RequestType is required.")
                .Must(RequestTypeKeys.IsWorkflowable)
                .WithMessage($"RequestType must be one of: {string.Join(", ", RequestTypeKeys.Workflowable)}.");

            RuleFor(x => x.Workflow.Stages).NotEmpty().WithMessage("At least one stage is required.");
            RuleForEach(x => x.Workflow.Stages).SetValidator(new RequestWorkflowStageInputValidator());
        }
    }

    public class UpdateRequestWorkflowValidator : AbstractValidator<UpdateRequestWorkflowCommand>
    {
        public UpdateRequestWorkflowValidator()
        {
            RuleFor(x => x.Workflow.Id).NotEmpty().WithMessage("Id is required.");
            RuleFor(x => x.Workflow.Stages).NotEmpty().WithMessage("At least one stage is required.");
            RuleForEach(x => x.Workflow.Stages).SetValidator(new RequestWorkflowStageInputValidator());
        }
    }

    public class RequestWorkflowStageInputValidator : AbstractValidator<RequestWorkflowStageInputDto>
    {
        public RequestWorkflowStageInputValidator()
        {
            RuleFor(x => x.Sequence).GreaterThan(0).WithMessage("Stage sequence starts at 1.");

            // A Fixed stage has nothing but its department to go on. A stage routed by the
            // requester's partner may leave it empty: that makes the stage partner-only, and a
            // requester the routing does not cover skips it. The service checks the rest — that
            // the workflow still has at least one stage everybody reaches, and that a
            // partner-only stage actually has partners routed to it.
            RuleFor(x => x.DepartmentId)
                .NotEmpty()
                .When(x => StageRoutingModes.Normalize(x.RoutingMode) != StageRoutingModes.ByRequesterPartner)
                .WithMessage("Each stage needs a department. Only a stage routed by the requester's "
                           + "partner may leave it empty.");

            RuleFor(x => x.StatusId).NotEmpty().WithMessage("Each stage needs a status.");
            RuleFor(x => x.NameEn).MaximumLength(200);
            RuleFor(x => x.NameAr).MaximumLength(200);

            RuleFor(x => x.RoutingMode)
                .Must(StageRoutingModes.IsValid)
                .When(x => !string.IsNullOrWhiteSpace(x.RoutingMode))
                .WithMessage($"RoutingMode must be one of: {string.Join(", ", StageRoutingModes.All)}.");

            // Shape only — that the partners and departments exist, belong to this branch and do
            // not repeat is checked in the service, where the database is available.
            RuleForEach(x => x.PartnerRoutes).ChildRules(route =>
            {
                route.RuleFor(r => r.PartnerId).NotEmpty().WithMessage("Each partner route needs a partner.");
                route.RuleFor(r => r.DepartmentId).NotEmpty().WithMessage("Each partner route needs a department.");
            });
        }
    }
}
