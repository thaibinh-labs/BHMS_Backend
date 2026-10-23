using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Properties;

internal sealed class BuildingConfiguration : IEntityTypeConfiguration<Building>
{
    public void Configure(EntityTypeBuilder<Building> builder)
    {
        builder.ToTable(
            "Buildings",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Buildings_Status",
                    $"\"Status\" IN ('{StatusValues.Active}', '{StatusValues.Inactive}')"
                );
                table.HasCheckConstraint(
                    "CK_Buildings_Code_NotBlank",
                    "length(btrim(\"Code\")) > 0 AND length(btrim(\"NormalizedCode\")) > 0"
                );
                table.HasCheckConstraint(
                    "CK_Buildings_Name_NotBlank",
                    "length(btrim(\"Name\")) > 0"
                );
            }
        );
        builder.HasKey(building => building.Id);
        builder
            .HasAlternateKey(building => new { building.PropertyId, building.Id })
            .HasName("AK_Buildings_PropertyId_Id");
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(building => building.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Buildings_Properties_PropertyId");
        builder
            .Property(building => building.Code)
            .HasConversion(code => code.Value, value => BusinessCode.Create(value))
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder
            .Property(building => building.NormalizedCode)
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder
            .HasIndex(building => new { building.PropertyId, building.NormalizedCode })
            .IsUnique()
            .HasDatabaseName(DatabaseConstraintNames.BuildingNormalizedCodeUnique);
        builder
            .Property(building => building.Name)
            .HasMaxLength(Building.NameMaxLength)
            .IsRequired();
        builder
            .Property(building => building.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => PropertyStatusExtensions.FromCanonicalValue(value)
            )
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(building => building.Version).IsRowVersion();
    }
}
