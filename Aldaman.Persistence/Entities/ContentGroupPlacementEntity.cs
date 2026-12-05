using Aldaman.Persistence.Enums;

namespace Aldaman.Persistence.Entities;

/// <summary>
/// Placement and sorting order of a content group in a specific UI location.
/// </summary>
public class ContentGroupPlacementEntity : BaseEntityAuditable
{
    public Guid ContentGroupId { get; set; }

    /// <summary>
    /// Target UI location where the content group is displayed.
    /// </summary>
    public PlaceToShowEnum PlaceToShow { get; set; }

    /// <summary>
    /// Sorting order of the content group within this specific location.
    /// </summary>
    public int Order { get; set; }

    // Navigation properties
    public virtual ContentGroupEntity ContentGroup { get; set; } = null!;
}
