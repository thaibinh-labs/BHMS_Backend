using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Properties;

internal sealed class BuildingConfiguration : IEntityTypeConfiguration<Building>
{
    public void Configure(EntityTypeBuilder<Building> builder)
    {
        builder.ToTable("Buildings", table =>
        {
            table.HasCheckConstraint(
                "CK_Buildings_Status",
                "\"Status\" IN ('active', 'inactive')");
            table.HasCheckConstraint(
                "CK_Buildings_Code_NotBlank",
                "length(btrim(\"Code\")) > 0 AND \"NormalizedCode\" = upper(btrim(\"Code\"))");
            table.HasCheckConstraint(
                "CK_Buildings_Name_NotBlank",
                "length(btrim(\"Name\")) > 0");
        });
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.PropertyId, x.Id })
            .HasName("AK_Buildings_PropertyId_Id");
        builder.HasOne<Property>().WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Restrict);
        builder.OwnsOne(x => x.Code, code =>
        {
            code.Property(v => v.Value)
                .HasColumnName("Code")
                .HasMaxLength(BusinessCode.MaxLength)
                .IsRequired();
            code.Ignore(v => v.NormalizedValue);
        });
        builder.Property<string>("NormalizedCode")
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder.HasIndex("PropertyId", "NormalizedCode")
            .IsUnique()
            .HasDatabaseName(DatabaseConstraintNames.BuildingNormalizedCodeUnique);
        builder.Property(x => x.Name)
            .HasMaxLength(200)
            .IsRequired();
        builder.Property(x => x.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                status => PropertyStatusExtensions.FromCanonicalValue(status))
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(x => x.Version).IsRowVersion();
    }
}
