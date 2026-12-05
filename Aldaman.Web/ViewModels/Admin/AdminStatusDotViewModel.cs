namespace Aldaman.Web.ViewModels.Admin;

public sealed class AdminStatusDotViewModel
{
    public bool IsDeleted { get; init; }
    public bool IsPublished { get; init; }
    public bool IsConcept => !IsDeleted && !IsPublished;
    public string? CssClass { get; init; }
}
