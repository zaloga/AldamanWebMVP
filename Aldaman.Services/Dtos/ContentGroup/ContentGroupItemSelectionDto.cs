namespace Aldaman.Services.Dtos.ContentGroup;

/// <summary>
/// Selected content item in a content group with its display order.
/// </summary>
public class ContentGroupItemSelectionDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public int Order { get; set; }
    public bool IsPublished { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsConcept => !IsDeleted && !IsPublished;
}
