namespace Aldaman.Services.Dtos.ContentGroup;

/// <summary>
/// DTO for creating or updating a content group with its localized content and selected items.
/// </summary>
public class ContentGroupEditDto
{
    public Guid? Id { get; set; }

    public bool IsPublished { get; set; } = true;
    public DateTime? PublishedAtUtc { get; set; }

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }

    public List<ContentGroupPlacementDto> Placements { get; set; } = new();

    public List<ContentGroupTranslationDto> Translations { get; set; } = new();

    public List<ContentGroupItemSelectionDto> SelectedItems { get; set; } = new();

    public List<ContentGroupItemOptionDto> AvailableContents { get; set; } = new();
}
