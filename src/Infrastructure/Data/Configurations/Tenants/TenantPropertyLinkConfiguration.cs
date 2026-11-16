using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Tenants;

internal sealed class TenantPropertyLinkConfiguration : IEntityTypeConfiguration<TenantPropertyLink>
{
    public void Configure(EntityTypeBuilder<TenantPropertyLink> builder)
    {
        builder.ToTable(
            "TenantPropertyLinks",
            table =>
                table.HasCheckConstraint(
                    "CK_TenantPropertyLinks_Period",
                    "\"EndedAt\" IS NULL OR \"EndedAt\" >= \"StartedAt\""
                )
        );
        builder.HasKey(link => link.Id);
        builder.Ignore(link => link.IsActive);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(link => link.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_TenantPropertyLinks_Properties_PropertyId");
        // At most one active link per Tenant and Property; read scope filters on it.
        builder
            .HasIndex(link => new { link.PropertyId, link.TenantId })
            .IsUnique()
            .HasFilter("\"EndedAt\" IS NULL")
            .HasDatabaseName("UX_TenantPropertyLinks_PropertyId_TenantId_Active");
        builder.HasIndex(link => link.TenantId);
    }
}
