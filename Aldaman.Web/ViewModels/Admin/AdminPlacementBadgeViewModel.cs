using Aldaman.Persistence.Enums;

namespace Aldaman.Web.ViewModels.Admin;

public sealed class AdminPlacementBadgeViewModel
{
    public required PlaceToShowEnum PlaceToShow { get; init; }
    public required int Order { get; init; }
    public bool ShowLabel { get; init; }
    public string? CssClass { get; init; }
}
