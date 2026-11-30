using BHMS_Backend.Application.Billing.Services;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Billing;

internal sealed class ServiceConfiguration : IEntityTypeConfiguration<ServiceDefinition>
{
    public void Configure(EntityTypeBuilder<ServiceDefinition> builder)
    {
        builder.ToTable(
            "Services",
            table =>
                table.HasCheckConstraint(
                    "CK_Services_Category",
                    $"\"Category\" IN ({Values.Of(ServiceValues.Categories)})"
                )
        );
        builder.HasKey(service => service.Id);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(service => service.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Services_Properties_PropertyId");
        builder
            .Property(service => service.Code)
            .HasConversion(code => code.Value, value => BusinessCode.Create(value))
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder
            .Property(service => service.NormalizedCode)
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder
            .Property(service => service.Name)
            .HasMaxLength(ServiceDefinition.NameMaxLength)
            .IsRequired();
        builder
            .Property(service => service.Category)
            .HasConversion(
                category => category.ToCanonicalValue(),
                value => ServiceValues.Parse<ServiceCategory>(ServiceValues.Categories, value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(service => service.Version).IsRowVersion();
        builder
            .HasIndex(service => new { service.PropertyId, service.NormalizedCode })
            .IsUnique()
            .HasDatabaseName(ServiceConstraintNames.CodeUnique);
        // One electricity and one water service per Property (DEC-091).
        builder
            .HasIndex(service => new { service.PropertyId, service.Category })
            .IsUnique()
            .HasFilter("\"Category\" <> 'other'")
            .HasDatabaseName(ServiceConstraintNames.UtilityUnique);
    }
}

internal sealed class PolicySeriesConfiguration : IEntityTypeConfiguration<ServicePolicySeries>
{
    public void Configure(EntityTypeBuilder<ServicePolicySeries> builder)
    {
        builder.ToTable(
            "PolicySeries",
            table =>
                table.HasCheckConstraint(
                    "CK_PolicySeries_Timing",
                    $"\"Timing\" IN ({Values.Of(ServiceValues.Timings)})"
                )
        );
        builder.HasKey(series => series.Id);
        builder
            .HasOne<ServiceDefinition>()
            .WithMany()
            .HasForeignKey(series => series.ServiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_PolicySeries_Services_ServiceId");
        builder
            .Property(series => series.Name)
            .HasMaxLength(ServiceDefinition.NameMaxLength)
            .IsRequired();
        builder
            .Property(series => series.Timing)
            .HasConversion(
                timing => timing.ToCanonicalValue(),
                value => ServiceValues.Parse<ChargeTiming>(ServiceValues.Timings, value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(series => series.Version).IsRowVersion();
        // Exactly one default per service; the create keeps "at least one".
        builder
            .HasIndex(series => series.ServiceId)
            .IsUnique()
            .HasFilter("\"IsDefault\"")
            .HasDatabaseName(ServiceConstraintNames.DefaultSeriesUnique);
        builder.HasIndex(series => series.PropertyId);
    }
}

internal sealed class PolicyVersionConfiguration : IEntityTypeConfiguration<ServicePolicyVersion>
{
    public void Configure(EntityTypeBuilder<ServicePolicyVersion> builder)
    {
        builder.ToTable(
            "PolicyVersions",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_PolicyVersions_Method",
                    $"\"Method\" IN ({Values.Of(ServiceValues.Methods)})"
                );
                table.HasCheckConstraint(
                    "CK_PolicyVersions_Status",
                    $"\"Status\" IN ({Values.Of(ServiceValues.VersionStatuses)})"
                );
                table.HasCheckConstraint(
                    "CK_PolicyVersions_StartMonth",
                    "EXTRACT(DAY FROM \"StartMonth\") = 1"
                );
                // A unit price only for metered and quantity methods, a fixed amount only for fixed ones.
                table.HasCheckConstraint(
                    "CK_PolicyVersions_Price",
                    "(\"Method\" IN ('metered_room', 'quantity')) = (\"UnitPrice\" IS NOT NULL) "
                        + "AND (\"Method\" IN ('fixed_per_room', 'fixed_per_person')) = (\"FixedAmount\" IS NOT NULL) "
                        + "AND coalesce(\"UnitPrice\", 0) >= 0 AND coalesce(\"FixedAmount\", 0) >= 0"
                );
            }
        );
        builder.HasKey(version => version.Id);
        builder
            .HasOne<ServicePolicySeries>()
            .WithMany()
            .HasForeignKey(version => version.SeriesId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_PolicyVersions_PolicySeries_SeriesId");
        builder
            .Property(version => version.Method)
            .HasConversion(
                method => method.ToCanonicalValue(),
                value => ServiceValues.Parse<CalculationMethod>(ServiceValues.Methods, value)
            )
            .HasMaxLength(32)
            .IsRequired();
        builder
            .Property(version => version.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value =>
                    ServiceValues.Parse<PolicyVersionStatus>(ServiceValues.VersionStatuses, value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(version => version.Note).HasMaxLength(ServicePolicyVersion.NoteMaxLength);
        builder.Property(version => version.Version).IsRowVersion();
        // Two active versions of a series never start in the same month.
        builder
            .HasIndex(version => new { version.SeriesId, version.StartMonth })
            .IsUnique()
            .HasFilter("\"Status\" = 'active'")
            .HasDatabaseName(ServiceConstraintNames.ActiveStartUnique);
        builder.HasIndex(version => version.PropertyId);
    }
}

internal static class Values
{
    internal static string Of(IEnumerable<string> values) =>
        string.Join(", ", values.Select(value => $"'{value}'"));
}
