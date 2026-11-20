using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using ErrorOr;
using FluentValidation;
using MediatR;

namespace Contracting.Application.Features.Business.EngineerRequest.Query.RequestWorkflow
{
    // Reading a request's workflow position, and the Cost Control / Finance item review.
    // All three are single calls into IEngineerRequestService, which owns the rules.

    public record GetRequestWorkflowStateQuery(Guid RequestId)
        : IRequest<ErrorOr<RequestWorkflowStateDto>>;

    public record GetItemReviewContextQuery(Guid RequestId)
        : IRequest<ErrorOr<RequestItemReviewSummaryDto>>;

    public record ReviewRequestItemsCommand(Guid RequestId, ReviewRequestItemsDto Review)
        : IRequest<ErrorOr<RequestItemReviewSummaryDto>>;

    public class GetRequestWorkflowStateHandler
        : IRequestHandler<GetRequestWorkflowStateQuery, ErrorOr<RequestWorkflowStateDto>>
    {
        private readonly IEngineerRequestService _service;
        public GetRequestWorkflowStateHandler(IEngineerRequestService service) => _service = service;

        public Task<ErrorOr<RequestWorkflowStateDto>> Handle(GetRequestWorkflowStateQuery request, CancellationToken cancellationToken)
            => _service.GetRequestWorkflowStateAsync(request.RequestId, cancellationToken);
    }

    public class GetItemReviewContextHandler
        : IRequestHandler<GetItemReviewContextQuery, ErrorOr<RequestItemReviewSummaryDto>>
    {
        private readonly IEngineerRequestService _service;
        public GetItemReviewContextHandler(IEngineerRequestService service) => _service = service;

        public Task<ErrorOr<RequestItemReviewSummaryDto>> Handle(GetItemReviewContextQuery request, CancellationToken cancellationToken)
            => _service.GetItemReviewContextAsync(request.RequestId, cancellationToken);
    }

    public class ReviewRequestItemsHandler
        : IRequestHandler<ReviewRequestItemsCommand, ErrorOr<RequestItemReviewSummaryDto>>
    {
        private readonly IEngineerRequestService _service;
        public ReviewRequestItemsHandler(IEngineerRequestService service) => _service = service;

        public Task<ErrorOr<RequestItemReviewSummaryDto>> Handle(ReviewRequestItemsCommand request, CancellationToken cancellationToken)
            => _service.ReviewRequestItemsAsync(request.RequestId, request.Review, cancellationToken);
    }

    public class ReviewRequestItemsValidator : AbstractValidator<ReviewRequestItemsCommand>
    {
        public ReviewRequestItemsValidator()
        {
            RuleFor(x => x.RequestId).NotEmpty();
            RuleFor(x => x.Review.Items).NotEmpty().WithMessage("At least one item decision is required.");
            RuleForEach(x => x.Review.Items).ChildRules(item =>
            {
                item.RuleFor(i => i.ItemId).NotEmpty().WithMessage("ItemId is required.");
                item.RuleFor(i => i.ApprovedQuantity)
                    .GreaterThanOrEqualTo(0)
                    .When(i => i.ApprovedQuantity.HasValue)
                    .WithMessage("Approved quantity cannot be negative.");
                item.RuleFor(i => i.ExclusionReason)
                    .NotEmpty()
                    .When(i => i.IsExcluded)
                    .WithMessage("A reason is required for every excluded item.")
                    .MaximumLength(500);
            });
        }
    }
}
