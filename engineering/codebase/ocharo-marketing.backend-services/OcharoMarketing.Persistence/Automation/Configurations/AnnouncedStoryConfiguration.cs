using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OcharoMarketing.Domain.Automation.Entities;

namespace OcharoMarketing.Persistence.Automation.Configurations;

/// <summary>Configures the announced story entity and its announced_stories table.</summary>
public sealed class AnnouncedStoryConfiguration : IEntityTypeConfiguration<AnnouncedStoryEntity>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AnnouncedStoryEntity> builder)
    {
        builder
            .ToTable("announced_stories");

        builder
            .HasKey(entity => entity.Link);
    }
}
