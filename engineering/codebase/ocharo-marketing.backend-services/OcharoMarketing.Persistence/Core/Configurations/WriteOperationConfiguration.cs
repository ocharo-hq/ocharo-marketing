using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OcharoMarketing.Domain.Core.Entities;

namespace OcharoMarketing.Persistence.Core.Configurations;

/// <summary>Configures the write operation entity and its write_operations table.</summary>
public sealed class WriteOperationConfiguration : IEntityTypeConfiguration<WriteOperationEntity>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WriteOperationEntity> builder)
    {
        builder
            .ToTable("write_operations");

        builder
            .HasKey(entity => new { entity.OrganizationId, entity.Id });

        builder
            .Property(entity => entity.Fingerprint)
            .HasMaxLength(64);

        builder
            .Property(entity => entity.ResultJson)
            .HasColumnType("jsonb");

        builder
            .Property(entity => entity.StartedAt)
            .HasConversion(OcharoMarketingDbContext.Utc);
    }
}
