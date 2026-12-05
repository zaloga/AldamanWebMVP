using Aldaman.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aldaman.Persistence.Configurations;

public class ContentGroupConfiguration : BaseEntityAuditableSoftDelConfiguration<ContentGroupEntity>
{
    public override void Configure(EntityTypeBuilder<ContentGroupEntity> builder)
    {
        base.Configure(builder);

        // Relationship: One ContentGroup -> Many Placements
        builder.HasMany(x => x.Placements)
            .WithOne(x => x.ContentGroup)
            .HasForeignKey(x => x.ContentGroupId)
            .OnDelete(DeleteBehavior.Cascade);

        // Relationship: One ContentGroup -> Many Translations
        builder.HasMany(x => x.Translations)
            .WithOne(x => x.ContentGroup)
            .HasForeignKey(x => x.ContentGroupId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
