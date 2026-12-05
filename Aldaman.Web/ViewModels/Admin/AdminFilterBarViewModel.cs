using Aldaman.Services.Dtos.General;

namespace Aldaman.Web.ViewModels.Admin;

public sealed class AdminFilterBarViewModel
{
    public required PagedResultBase PagedResult { get; init; }
    public required string ActiveTitle { get; init; }
    public required string DeletedTitle { get; init; }
    public string ActiveIcon { get; init; } = "bi-collection";
    public string DeletedIcon { get; init; } = "bi-trash";
    public required string DefaultSortBy { get; init; }
    public bool DefaultSortDescending { get; init; }
}
