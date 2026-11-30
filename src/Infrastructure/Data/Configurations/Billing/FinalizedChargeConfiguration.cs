using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Billing;

internal sealed class FinalizedChargeConfiguration : IEntityTypeConfiguration<FinalizedCharge>
{
    public void Configure(EntityTypeBuilder<FinalizedCharge> builder)
    {
        builder.ToTable(
            "FinalizedCharges",
            table =>
            {
                table.HasCheckConstraint("CK_FinalizedCharges_Amount", "\"Amount\" >= 0");
                table.HasCheckConstraint(
                    "CK_FinalizedCharges_Method",
                    $"\"Method\" IN ({Values.Of(ServiceValues.Methods)})"
                );
            }
        );
        builder.HasKey(charge => charge.Id);
        builder
            .HasOne<BillingPeriod>()
            .WithMany()
            .HasForeignKey(charge => charge.BillingPeriodId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_FinalizedCharges_BillingPeriods_BillingPeriodId");
        builder
            .HasOne<Contract>()
            .WithMany()
            .HasForeignKey(charge => charge.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_FinalizedCharges_Contracts_ContractId");
        builder
            .HasOne<ServiceDefinition>()
            .WithMany()
            .HasForeignKey(charge => charge.ServiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_FinalizedCharges_Services_ServiceId");
        builder
            .HasOne<ServicePolicyVersion>()
            .WithMany()
            .HasForeignKey(charge => charge.PolicyVersionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_FinalizedCharges_PolicyVersions_PolicyVersionId");
        builder
            .Property(charge => charge.Method)
            .HasConversion(
                method => method.ToCanonicalValue(),
                value => ServiceValues.Parse<CalculationMethod>(ServiceValues.Methods, value)
            )
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(charge => charge.Breakdown).HasColumnType("jsonb").IsRequired();
        // One finalized charge per Contract, service and period (REQ-CHARGE-005).
        builder
            .HasIndex(charge => new
            {
                charge.BillingPeriodId,
                charge.ContractId,
                charge.ServiceId,
            })
            .IsUnique()
            .HasDatabaseName("UX_FinalizedCharges_Period_Contract_Service");
        builder.HasIndex(charge => new { charge.SeriesId, charge.PeriodMonth });
        builder.HasIndex(charge => new { charge.ContractId, charge.PeriodMonth });
        builder.HasIndex(charge => charge.PolicyVersionId);
    }
}

internal sealed class ContractChargeFinalizationConfiguration
    : IEntityTypeConfiguration<ContractChargeFinalization>
{
    public void Configure(EntityTypeBuilder<ContractChargeFinalization> builder)
    {
        builder.ToTable("ContractChargeFinalizations");
        builder.HasKey(mark => mark.Id);
        builder
            .HasOne<BillingPeriod>()
            .WithMany()
            .HasForeignKey(mark => mark.BillingPeriodId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ContractChargeFinalizations_BillingPeriods_BillingPeriodId");
        builder
            .HasOne<Contract>()
            .WithMany()
            .HasForeignKey(mark => mark.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ContractChargeFinalizations_Contracts_ContractId");
        builder
            .HasIndex(mark => new { mark.BillingPeriodId, mark.ContractId })
            .IsUnique()
            .HasDatabaseName("UX_ContractChargeFinalizations_Period_Contract");
        builder.HasIndex(mark => new { mark.ContractId, mark.PeriodMonth });
    }
}
