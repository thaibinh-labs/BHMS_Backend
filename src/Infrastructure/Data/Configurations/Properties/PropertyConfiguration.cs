using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Properties;

internal sealed class PropertyConfiguration : IEntityTypeConfiguration<Property>
{
    public void Configure(EntityTypeBuilder<Property> builder)
    {
        builder.ToTable(
            "Properties",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Properties_Status",
                    $"\"Status\" IN ('{StatusValues.Active}', '{StatusValues.Inactive}')"
                );
                table.HasCheckConstraint(
                    "CK_Properties_Code_NotBlank",
                    "length(btrim(\"Code\")) > 0 AND length(btrim(\"NormalizedCode\")) > 0"
                );
                table.HasCheckConstraint(
                    "CK_Properties_Name_NotBlank",
                    "length(btrim(\"Name\")) > 0"
                );
            }
        );

        builder.HasKey(property => property.Id);

        builder.OwnsOne(
            property => property.Code,
            code =>
            {
                code.Property(value => value.Value)
                    .HasColumnName("Code")
                    .HasMaxLength(BusinessCode.MaxLength)
                    .IsRequired();
                code.Property(value => value.NormalizedValue)
                    .HasColumnName("NormalizedCode")
                    .HasMaxLength(BusinessCode.MaxLength)
                    .IsRequired();
                code.HasIndex(value => value.NormalizedValue)
                    .IsUnique()
                    .HasDatabaseName(DatabaseConstraintNames.PropertyNormalizedCodeUnique);
            }
        );

        builder
            .Property(property => property.Name)
            .HasMaxLength(Property.NameMaxLength)
            .IsRequired();
        builder.Property(property => property.Address).HasMaxLength(Property.AddressMaxLength);
        builder
            .Property(property => property.Description)
            .HasMaxLength(Property.DescriptionMaxLength);
        builder
            .Property(property => property.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => PropertyStatusExtensions.FromCanonicalValue(value)
            )
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(property => property.Version).IsRowVersion();
    }
}
