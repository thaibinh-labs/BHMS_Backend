using BHMS_Backend.Application.Billing.Charges;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Billing;

internal sealed class ServiceUsageConfiguration : IEntityTypeConfiguration<ServiceUsage>
{
    public void Configure(EntityTypeBuilder<ServiceUsage> builder)
    {
        builder.ToTable(
            "ServiceUsages",
            table =>
            {
                table.HasCheckConstraint("CK_ServiceUsages_Quantity", "\"Quantity\" >= 0");
                table.HasCheckConstraint(
                    "CK_ServiceUsages_Status",
                    $"\"Status\" IN ({Values.Of(ReadingStatusValues.All)})"
                );
            }
        );
        builder.HasKey(usage => usage.Id);
        builder
            .HasOne<BillingPeriod>()
            .WithMany()
            .HasForeignKey(usage => usage.BillingPeriodId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ServiceUsages_BillingPeriods_BillingPeriodId");
        builder
            .HasOne<Contract>()
            .WithMany()
            .HasForeignKey(usage => usage.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ServiceUsages_Contracts_ContractId");
        builder
            .HasOne<ServiceDefinition>()
            .WithMany()
            .HasForeignKey(usage => usage.ServiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ServiceUsages_Services_ServiceId");
        builder
            .Property(usage => usage.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => MeterValueExtensions.ParseReadingStatus(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(usage => usage.Reason).HasMaxLength(ServiceUsage.ReasonMaxLength);
        // One official usage per Contract, service and period.
        builder
            .HasIndex(usage => new
            {
                usage.BillingPeriodId,
                usage.ContractId,
                usage.ServiceId,
            })
            .IsUnique()
            .HasFilter("\"Status\" = 'official'")
            .HasDatabaseName(ChargeConstraintNames.OneUsagePerService);
    }
}
