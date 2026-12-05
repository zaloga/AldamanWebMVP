using Aldaman.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aldaman.Persistence.Configurations;

public class ContentGroupPlacementConfiguration : BaseEntityAuditableConfiguration<ContentGroupPlacementEntity>
{
    public override void Configure(EntityTypeBuilder<ContentGroupPlacementEntity> builder)
    {
        base.Configure(builder);

        builder.Property(x => x.PlaceToShow)
            .IsRequired();

        builder.Property(x => x.Order)
            .IsRequired()
            .HasDefaultValue(0);

        // Unique constraint for Group + Location
        builder.HasIndex(x => new { x.ContentGroupId, x.PlaceToShow })
            .IsUnique();

        // Composite index for fast navigation lookup & sorting per location
        builder.HasIndex(x => new { x.PlaceToShow, x.Order });
    }
}
