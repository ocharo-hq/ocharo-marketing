using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OcharoMarketing.Domain.Inquiries.Entities;

namespace OcharoMarketing.Persistence.Inquiries.Configurations;

/// <summary>Configures the enquiry entity and its inquiries table.</summary>
public sealed class InquiryConfiguration : IEntityTypeConfiguration<InquiryEntity>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<InquiryEntity> builder)
    {
        builder
            .ToTable("inquiries");

        builder
            .HasKey(entity => entity.Id);

        builder
            .Property(entity => entity.Fingerprint)
            .HasMaxLength(64);

        builder
            .Property(entity => entity.Name)
            .HasMaxLength(200);

        builder
            .Property(entity => entity.Contact)
            .HasMaxLength(200);

        builder
            .Property(entity => entity.SourcePath)
            .HasMaxLength(500);

        builder
            .Property(entity => entity.ProductId)
            .HasMaxLength(200);

        builder
            .Property(entity => entity.AssignedTo)
            .HasMaxLength(200);

        builder
            .Property(entity => entity.NextStep)
            .HasMaxLength(500);

        builder
            .Property(entity => entity.FollowUpAt)
            .HasConversion(OcharoMarketingDbContext.Utc);

        builder
            .Property(entity => entity.CreatedAt)
            .HasConversion(OcharoMarketingDbContext.Utc);

        builder
            .Property(entity => entity.UpdatedAt)
            .HasConversion(OcharoMarketingDbContext.Utc);
    }
}
