namespace Aldaman.Web.ViewModels.Admin;

public sealed class AdminOrderBadgeViewModel
{
    public required int Order { get; init; }
    public string Tooltip { get; init; } = string.Empty;
    public string? CssClass { get; init; }
}
