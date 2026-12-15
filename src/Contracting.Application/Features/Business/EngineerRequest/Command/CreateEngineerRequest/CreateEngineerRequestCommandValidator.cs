using Contracting.Shared.Resources;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace Contracting.Application.Features.Business.EngineerRequest.Command.CreateEngineerRequest
{
    public class CreateEngineerRequestCommandValidator : AbstractValidator<CreateEngineerRequestCommand>
    {
        public CreateEngineerRequestCommandValidator(IStringLocalizer<SharedResources> localizer)
        {
            RuleFor(x => x.Request.ProjectId)
                .Must(id => id == null || id != Guid.Empty)
                .WithMessage(localizer[SharedResourcesKeys.InvalidGuid]);

            RuleFor(x => x.Request.DepartmentId)
                .Must(id => id == null || id != Guid.Empty)
                .WithMessage(localizer[SharedResourcesKeys.InvalidGuid]);

            RuleFor(x => x.Request.PriorityId)
                .Must(id => id == null || id != Guid.Empty)
                .WithMessage(localizer[SharedResourcesKeys.InvalidGuid]);
            
            // The title column is nvarchar(500); without this rule a longer title reached SQL
            // and came back as a truncation error (a 500) instead of a readable message.
            RuleFor(x => x.Request.RequestTitle)
                .MaximumLength(500).WithMessage(string.Format(localizer[SharedResourcesKeys.TitleMaxLength], 500));

            // The description column is nvarchar(max), so this is a sanity cap, not a storage
            // limit — it must stay in step with the update validator.
            RuleFor(x => x.Request.Descreption)
                .MaximumLength(10000).WithMessage(string.Format(localizer[SharedResourcesKeys.DescriptionMaxLength], 10000));
        }
    }
}