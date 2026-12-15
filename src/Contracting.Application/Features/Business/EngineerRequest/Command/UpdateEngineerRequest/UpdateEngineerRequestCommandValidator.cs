using Contracting.Shared.Resources;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace Contracting.Application.Features.Business.EngineerRequest.Command.UpdateEngineerRequest
{
    public class UpdateEngineerRequestCommandValidator : AbstractValidator<UpdateEngineerRequestCommand>
    {
        public UpdateEngineerRequestCommandValidator(IStringLocalizer<SharedResources> localizer)
        {
            RuleFor(x => x.Request.Id)
                .NotEmpty().WithMessage(localizer[SharedResourcesKeys.Required]);

            RuleFor(x => x.Request.ProjectId)
                .Must(id => id == null || id != Guid.Empty)
                .WithMessage(localizer[SharedResourcesKeys.InvalidGuid]);

            RuleFor(x => x.Request.DepartmentId)
                .Must(id => id == null || id != Guid.Empty)
                .WithMessage(localizer[SharedResourcesKeys.InvalidGuid]);

            RuleFor(x => x.Request.PriorityId)
                .Must(id => id == null || id != Guid.Empty)
                .WithMessage(localizer[SharedResourcesKeys.InvalidGuid]);

            RuleFor(x => x.Request.RequestTitle)
                .MaximumLength(500).WithMessage(string.Format(localizer[SharedResourcesKeys.TitleMaxLength], 500));

            // 10,000 to match the create validator. It used to be 1,000 here, so a description
            // that was accepted on create could not be saved again on edit.
            RuleFor(x => x.Request.Descreption)
                .MaximumLength(10000).WithMessage(string.Format(localizer[SharedResourcesKeys.DescriptionMaxLength], 10000));
        }
    }
}