using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OcharoMarketing.Domain.Inquiries.Entities;

namespace OcharoMarketing.Persistence.Inquiries.Configurations;

/// <summary>Configures the enquiry activity entity and its inquiry_activities table.</summary>
public sealed class InquiryActivityConfiguration : IEntityTypeConfiguration<InquiryActivityEntity>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<InquiryActivityEntity> builder)
    {
        builder
            .ToTable("inquiry_activities");

        builder
            .HasKey(entity => new { entity.InquiryId, entity.Revision });

        builder
            .Property(entity => entity.Actor)
            .HasMaxLength(200);

        builder
            .Property(entity => entity.AssignedTo)
            .HasMaxLength(200);

        builder
            .Property(entity => entity.NextStep)
            .HasMaxLength(500);

        builder
            .Property(entity => entity.RecordedAt)
            .HasConversion(OcharoMarketingDbContext.Utc);

        builder
            .Property(entity => entity.FollowUpAt)
            .HasConversion(OcharoMarketingDbContext.Utc);

        builder
            .HasOne<InquiryEntity>()
            .WithMany()
            .HasForeignKey(entity => entity.InquiryId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
