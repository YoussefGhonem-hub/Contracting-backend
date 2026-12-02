using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using ErrorOr;
using FluentValidation;
using MediatR;

namespace Contracting.Application.Features.Business.FinancialClearance.Query.LineItemReview
{
    /// <summary>
    /// The Cost Control / Finance line review for financial clearance requests. Mirrors the engineer-request
    /// review so one client screen serves every request type; the figure under review is a decimal
    /// here, and each row says what it means via <c>amountKind</c>.
    /// </summary>
    public record GetFinancialClearanceLineItemReviewContextQuery(Guid Id)
        : IRequest<ErrorOr<LineItemReviewSummaryDto>>;

    public record ReviewFinancialClearanceLineItemsCommand(Guid Id, ReviewLineItemsDto Review)
        : IRequest<ErrorOr<LineItemReviewSummaryDto>>;

    public class GetFinancialClearanceLineItemReviewContextHandler
        : IRequestHandler<GetFinancialClearanceLineItemReviewContextQuery, ErrorOr<LineItemReviewSummaryDto>>
    {
        private readonly IFinancialClearanceService _service;
        public GetFinancialClearanceLineItemReviewContextHandler(IFinancialClearanceService service) => _service = service;

        public Task<ErrorOr<LineItemReviewSummaryDto>> Handle(
            GetFinancialClearanceLineItemReviewContextQuery request, CancellationToken cancellationToken)
            => _service.GetLineItemReviewContextAsync(request.Id, cancellationToken);
    }

    public class ReviewFinancialClearanceLineItemsHandler
        : IRequestHandler<ReviewFinancialClearanceLineItemsCommand, ErrorOr<LineItemReviewSummaryDto>>
    {
        private readonly IFinancialClearanceService _service;
        public ReviewFinancialClearanceLineItemsHandler(IFinancialClearanceService service) => _service = service;

        public Task<ErrorOr<LineItemReviewSummaryDto>> Handle(
            ReviewFinancialClearanceLineItemsCommand request, CancellationToken cancellationToken)
            => _service.ReviewLineItemsAsync(request.Id, request.Review, cancellationToken);
    }

    public class ReviewFinancialClearanceLineItemsValidator : AbstractValidator<ReviewFinancialClearanceLineItemsCommand>
    {
        public ReviewFinancialClearanceLineItemsValidator()
        {
            RuleFor(x => x.Id).NotEmpty();
            RuleFor(x => x.Review.Items).NotEmpty()
                .WithMessage("At least one item decision is required.");
            RuleForEach(x => x.Review.Items).ChildRules(item =>
            {
                item.RuleFor(i => i.ItemId).NotEmpty().WithMessage("ItemId is required.");
                item.RuleFor(i => i.ApprovedAmount)
                    .GreaterThanOrEqualTo(0)
                    .When(i => i.ApprovedAmount.HasValue)
                    .WithMessage("The approved figure cannot be negative.");
                item.RuleFor(i => i.ExclusionReason)
                    .NotEmpty()
                    .When(i => i.IsExcluded)
                    .WithMessage("A reason is required for every excluded item.")
                    .MaximumLength(500);
            });
        }
    }
}
