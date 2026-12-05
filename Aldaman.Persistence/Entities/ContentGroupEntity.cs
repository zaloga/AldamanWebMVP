namespace Aldaman.Persistence.Entities;

/// <summary>
/// Grouping entity for content items.
/// </summary>
public class ContentGroupEntity : BaseEntityAuditableSoftDel
{
    /// <summary>
    /// Publication timestamp in UTC.
    /// </summary>
    public DateTime? PublishedAtUtc { get; set; }

    /// <summary>
    /// Indicates whether the content group is published.
    /// </summary>
    public bool IsPublished { get; set; } = true;

    // Navigation properties
    public virtual ICollection<ContentGroupPlacementEntity> Placements { get; set; } = new List<ContentGroupPlacementEntity>();
    public virtual ICollection<ContentGroupTranslationEntity> Translations { get; set; } = new List<ContentGroupTranslationEntity>();
    public virtual ICollection<ContentGroupContentEntity> Contents { get; set; } = new List<ContentGroupContentEntity>();
}
