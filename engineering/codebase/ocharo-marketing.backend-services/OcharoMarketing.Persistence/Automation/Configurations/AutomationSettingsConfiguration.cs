using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OcharoMarketing.Domain.Automation.Entities;

namespace OcharoMarketing.Persistence.Automation.Configurations;

/// <summary>Configures the automation settings entity and its one-row automation_settings table.</summary>
public sealed class AutomationSettingsConfiguration : IEntityTypeConfiguration<AutomationSettingsEntity>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AutomationSettingsEntity> builder)
    {
        builder
            .ToTable("automation_settings");

        builder
            .HasKey(entity => entity.Id);

        builder
            .Property(entity => entity.Id)
            .ValueGeneratedNever();

        builder
            .Property(entity => entity.Json)
            .HasColumnType("jsonb");
    }
}
