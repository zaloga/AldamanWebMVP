using Aldaman.Persistence.Entities;
using Aldaman.Persistence.Enums;
using Aldaman.Services.Dtos.ContentGroup;
using Aldaman.Services.Resources;
using FluentValidation;
using Microsoft.Extensions.Localization;

namespace Aldaman.Services.Validators.ContentGroup;

public class ContentGroupTranslationDtoValidator : AbstractValidator<ContentGroupTranslationDto>
{
    public ContentGroupTranslationDtoValidator(IStringLocalizer<ValidationResources> localizer)
    {
        RuleFor(x => x.Title)
            .NotEmpty()
            .WithMessage(localizer[ValidationResources.PageNameRequiredIfTranslationNotEmpty])
            .When(x => !IsTranslationEmpty(x));

        RuleFor(x => x.Slug)
            .NotEmpty()
            .WithMessage(localizer[ValidationResources.SlugRequiredIfTranslationNotEmpty])
            .When(x => !IsTranslationEmpty(x));

        RuleFor(x => x.Title)
            .MaximumLength(ContentGroupTranslationEntity.TitleMaxLength)
            .WithMessage(localizer[ValidationResources.GenericMaxLength, ContentGroupTranslationEntity.TitleMaxLength]);

        RuleFor(x => x.Slug)
            .MaximumLength(ContentGroupTranslationEntity.SlugMaxLength)
            .WithMessage(localizer[ValidationResources.GenericMaxLength, ContentGroupTranslationEntity.SlugMaxLength]);
    }

    private static bool IsTranslationEmpty(ContentGroupTranslationDto dto)
    {
        return string.IsNullOrWhiteSpace(dto.Title) &&
               string.IsNullOrWhiteSpace(dto.Slug);
    }
}

public class ContentGroupEditDtoValidator : AbstractValidator<ContentGroupEditDto>
{
    public ContentGroupEditDtoValidator(IStringLocalizer<ValidationResources> localizer)
    {
        RuleForEach(x => x.Translations).SetValidator(new ContentGroupTranslationDtoValidator(localizer));

        RuleForEach(x => x.Placements)
            .Must(p => !p.IsSelected || (Enum.IsDefined(p.PlaceToShow) && p.PlaceToShow != PlaceToShowEnum.None))
            .WithMessage(localizer[ValidationResources.InvalidPlacementLocation]);

        RuleFor(x => x.Placements)
            .Must(HaveUniqueSelectedLocations)
            .WithMessage(localizer[ValidationResources.DuplicatePlacementLocation]);
    }

    private static bool HaveUniqueSelectedLocations(List<ContentGroupPlacementDto>? placements)
    {
        if (placements == null || placements.Count == 0)
        {
            return true;
        }

        HashSet<PlaceToShowEnum> seen = [];
        foreach (ContentGroupPlacementDto placement in placements)
        {
            if (placement.IsSelected && !seen.Add(placement.PlaceToShow))
            {
                return false;
            }
        }

        return true;
    }
}
