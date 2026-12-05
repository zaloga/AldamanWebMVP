using Aldaman.Persistence.Enums;

namespace Aldaman.Services.Dtos.ContentGroup;

/// <summary>
/// DTO representing a content group placement in a specific location and its order there.
/// </summary>
public class ContentGroupPlacementDto
{
    public PlaceToShowEnum PlaceToShow { get; set; }
    public bool IsSelected { get; set; }
    public int Order { get; set; }
}
