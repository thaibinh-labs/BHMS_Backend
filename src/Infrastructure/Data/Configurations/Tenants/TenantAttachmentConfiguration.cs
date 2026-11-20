using BHMS_Backend.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Tenants;

internal sealed class TenantAttachmentConfiguration : IEntityTypeConfiguration<TenantAttachment>
{
    public void Configure(EntityTypeBuilder<TenantAttachment> builder)
    {
        builder.ToTable(
            "TenantAttachments",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_TenantAttachments_Side",
                    $"\"Side\" IN ({string.Join(", ", AttachmentSide.All.Select(side => $"'{side}'"))})"
                );
                table.HasCheckConstraint(
                    "CK_TenantAttachments_Size",
                    $"\"Size\" BETWEEN 1 AND {TenantAttachment.MaxSize}"
                );
            }
        );
        builder.HasKey(attachment => attachment.Id);
        builder.Property(attachment => attachment.Side).IsRequired().HasMaxLength(10);
        builder
            .Property(attachment => attachment.ContentType)
            .IsRequired()
            .HasMaxLength(TenantAttachment.ContentTypeMaxLength);
        builder
            .Property(attachment => attachment.BlobKey)
            .IsRequired()
            .HasMaxLength(TenantAttachment.BlobKeyMaxLength);
        // One file per side, so a Tenant never holds more than two.
        builder
            .HasIndex(attachment => new { attachment.TenantId, attachment.Side })
            .IsUnique()
            .HasDatabaseName("UX_TenantAttachments_TenantId_Side");
    }
}
