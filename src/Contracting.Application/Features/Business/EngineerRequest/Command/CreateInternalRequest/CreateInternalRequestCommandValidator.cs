using Contracting.Shared.Resources;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace Contracting.Application.Features.Business.EngineerRequest.Command.CreateInternalRequest
{
    /// <summary>
    /// Internal requests had no validator at all, so a title or description longer than its
    /// column reached SQL Server and came back as a truncation error — a 500 with no usable
    /// message. The limits here match <c>CreateEngineerRequestCommandValidator</c>, so both
    /// ways of raising a request behave the same.
    /// </summary>
    public class CreateInternalRequestCommandValidator : AbstractValidator<CreateInternalRequestCommand>
    {
        public CreateInternalRequestCommandValidator(IStringLocalizer<SharedResources> localizer)
        {
            RuleFor(x => x.Request.DepartmentId)
                .NotEmpty().WithMessage(localizer[SharedResourcesKeys.Required]);

            RuleFor(x => x.Request.PriorityId)
                .Must(id => id == null || id != Guid.Empty)
                .WithMessage(localizer[SharedResourcesKeys.InvalidGuid]);

            RuleFor(x => x.Request.AssignToEngineerId)
                .Must(id => id == null || id != Guid.Empty)
                .WithMessage(localizer[SharedResourcesKeys.InvalidGuid]);

            RuleFor(x => x.Request.RequestTitle)
                .MaximumLength(500).WithMessage(string.Format(localizer[SharedResourcesKeys.TitleMaxLength], 500));

            RuleFor(x => x.Request.Descreption)
                .MaximumLength(10000).WithMessage(string.Format(localizer[SharedResourcesKeys.DescriptionMaxLength], 10000));
        }
    }
}
