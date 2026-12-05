namespace Aldaman.Persistence.Entities;

/// <summary>
/// Grouping entity for content items.
/// </summary>
public class ContentGroupEntity : BaseEntityAuditableSoftDel
{
    // Navigation properties
    public virtual ICollection<ContentGroupPlacementEntity> Placements { get; set; } = new List<ContentGroupPlacementEntity>();
    public virtual ICollection<ContentGroupTranslationEntity> Translations { get; set; } = new List<ContentGroupTranslationEntity>();
    public virtual ICollection<ContentGroupContentEntity> Contents { get; set; } = new List<ContentGroupContentEntity>();
}
