using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Properties;

internal sealed class FloorConfiguration : IEntityTypeConfiguration<Floor>
{
    public void Configure(EntityTypeBuilder<Floor> builder)
    {
        builder.ToTable(
            "Floors",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Floors_Status",
                    $"\"Status\" IN ('{StatusValues.Active}', '{StatusValues.Inactive}')"
                );
                table.HasCheckConstraint(
                    "CK_Floors_Code_NotBlank",
                    "length(btrim(\"Code\")) > 0 AND length(btrim(\"NormalizedCode\")) > 0"
                );
                table.HasCheckConstraint("CK_Floors_Name_NotBlank", "length(btrim(\"Name\")) > 0");
                table.HasCheckConstraint(
                    "CK_Floors_DisplayOrder",
                    "\"DisplayOrder\" IS NULL OR \"DisplayOrder\" >= 0"
                );
            }
        );
        builder.HasKey(floor => floor.Id);
        builder
            .HasAlternateKey(floor => new
            {
                floor.PropertyId,
                floor.BuildingId,
                floor.Id,
            })
            .HasName("AK_Floors_PropertyId_BuildingId_Id");
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(floor => floor.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Floors_Properties_PropertyId");
        builder
            .HasOne<Building>()
            .WithMany()
            .HasForeignKey(floor => new { floor.PropertyId, floor.BuildingId })
            .HasPrincipalKey(building => new { building.PropertyId, building.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Floors_Buildings_PropertyId_BuildingId");
        builder
            .Property(floor => floor.Code)
            .HasConversion(code => code.Value, value => BusinessCode.Create(value))
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder
            .Property(floor => floor.NormalizedCode)
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder
            .HasIndex(floor => new { floor.BuildingId, floor.NormalizedCode })
            .IsUnique()
            .HasDatabaseName(DatabaseConstraintNames.FloorNormalizedCodeUnique);
        builder.Property(floor => floor.Name).HasMaxLength(Floor.NameMaxLength).IsRequired();
        builder
            .Property(floor => floor.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => PropertyStatusExtensions.FromCanonicalValue(value)
            )
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(floor => floor.Version).IsRowVersion();
    }
}
