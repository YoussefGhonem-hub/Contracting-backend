using Contracting.Infrustructure.Inteface.business;
using Contracting.Shared.BusinessDtos.RequestWorkflowDtos;
using ErrorOr;
using FluentValidation;
using MediatR;

namespace Contracting.Application.Features.Business.LaborAttendance.Query.LineItemReview
{
    /// <summary>
    /// The Cost Control / Finance line review for labor attendance requests. Mirrors the engineer-request
    /// review so one client screen serves every request type; the figure under review is a decimal
    /// here, and each row says what it means via <c>amountKind</c>.
    /// </summary>
    public record GetLaborAttendanceLineItemReviewContextQuery(Guid Id)
        : IRequest<ErrorOr<LineItemReviewSummaryDto>>;

    public record ReviewLaborAttendanceLineItemsCommand(Guid Id, ReviewLineItemsDto Review)
        : IRequest<ErrorOr<LineItemReviewSummaryDto>>;

    public class GetLaborAttendanceLineItemReviewContextHandler
        : IRequestHandler<GetLaborAttendanceLineItemReviewContextQuery, ErrorOr<LineItemReviewSummaryDto>>
    {
        private readonly ILaborAttendanceService _service;
        public GetLaborAttendanceLineItemReviewContextHandler(ILaborAttendanceService service) => _service = service;

        public Task<ErrorOr<LineItemReviewSummaryDto>> Handle(
            GetLaborAttendanceLineItemReviewContextQuery request, CancellationToken cancellationToken)
            => _service.GetLineItemReviewContextAsync(request.Id, cancellationToken);
    }

    public class ReviewLaborAttendanceLineItemsHandler
        : IRequestHandler<ReviewLaborAttendanceLineItemsCommand, ErrorOr<LineItemReviewSummaryDto>>
    {
        private readonly ILaborAttendanceService _service;
        public ReviewLaborAttendanceLineItemsHandler(ILaborAttendanceService service) => _service = service;

        public Task<ErrorOr<LineItemReviewSummaryDto>> Handle(
            ReviewLaborAttendanceLineItemsCommand request, CancellationToken cancellationToken)
            => _service.ReviewLineItemsAsync(request.Id, request.Review, cancellationToken);
    }

    public class ReviewLaborAttendanceLineItemsValidator : AbstractValidator<ReviewLaborAttendanceLineItemsCommand>
    {
        public ReviewLaborAttendanceLineItemsValidator()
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
