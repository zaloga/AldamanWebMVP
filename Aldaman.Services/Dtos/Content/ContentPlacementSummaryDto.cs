namespace Aldaman.Services.Dtos.Content;

/// <summary>
/// Summary of a content group placement for a content item in admin lists.
/// </summary>
public class ContentPlacementSummaryDto
{
    public Guid ContentGroupId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int Order { get; set; }
    public bool IsPublished { get; set; }
    public bool IsDeleted { get; set; }
}
