using Contracting.Shared.Constants;
using Contracting.Shared.Resources;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace Contracting.Application.Features.Master.Status.Command.UpdateStatus
{
    public class UpdateStatusCommandValidator : AbstractValidator<UpdateStatusCommand>
    {
        public UpdateStatusCommandValidator(IStringLocalizer<SharedResources> localizer)
        {
            RuleFor(x => x.Status.Id)
                .NotEmpty().WithMessage(localizer[SharedResourcesKeys.Required]);

            RuleFor(x => x.Status.nameEn)
                .NotEmpty().WithMessage(localizer[SharedResourcesKeys.NameEnRequired])
                .MaximumLength(100).WithMessage(string.Format(localizer[SharedResourcesKeys.NameEnMaxLength], 100));

            RuleFor(x => x.Status.nameAr)
                .NotEmpty().WithMessage(localizer[SharedResourcesKeys.NameArRequired])
                .MaximumLength(100).WithMessage(string.Format(localizer[SharedResourcesKeys.NameArMaxLength], 100));

            RuleFor(x => x.Status.Code)
                .NotEmpty().WithMessage(localizer[SharedResourcesKeys.CodeRequired])
                .MaximumLength(50).WithMessage(string.Format(localizer[SharedResourcesKeys.CodeMaxLength], 50));
            
            RuleFor(x => x.Status.orderNumber)
                .GreaterThan(0).WithMessage(localizer[SharedResourcesKeys.OrderNumberGreaterThanZero]);

            // Null means "leave the current kind alone", so clients that do not send it are unaffected.
            RuleFor(x => x.Status.Kind)
                .Must(StatusKinds.IsValid)
                .When(x => !string.IsNullOrWhiteSpace(x.Status.Kind))
                .WithMessage($"Kind must be one of: {string.Join(", ", StatusKinds.All)}.");
        }
    }
}