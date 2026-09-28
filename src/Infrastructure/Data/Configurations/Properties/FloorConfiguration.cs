using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Properties;

internal sealed class FloorConfiguration : IEntityTypeConfiguration<Floor>
{
    public void Configure(EntityTypeBuilder<Floor> builder)
    {
        builder.ToTable("Floors", table =>
        {
            table.HasCheckConstraint(
                "CK_Floors_Status",
                "\"Status\" IN ('active', 'inactive')");
            table.HasCheckConstraint(
                "CK_Floors_Code_NotBlank",
                "length(btrim(\"Code\")) > 0 AND \"NormalizedCode\" = upper(btrim(\"Code\"))");
            table.HasCheckConstraint(
                "CK_Floors_Name_NotBlank",
                "length(btrim(\"Name\")) > 0");
        });
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.PropertyId, x.BuildingId, x.Id })
            .HasName("AK_Floors_PropertyId_BuildingId_Id");
        builder.HasOne<Building>().WithMany().HasForeignKey(x => new { x.PropertyId, x.BuildingId })
            .HasPrincipalKey(x => new { x.PropertyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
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
        builder.HasIndex("PropertyId", "BuildingId", "NormalizedCode")
            .IsUnique()
            .HasDatabaseName(DatabaseConstraintNames.FloorNormalizedCodeUnique);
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
