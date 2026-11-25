using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Domain.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Contracts;

internal sealed class ContractDepositConfiguration : IEntityTypeConfiguration<ContractDeposit>
{
    public void Configure(EntityTypeBuilder<ContractDeposit> builder)
    {
        builder.ToTable(
            "ContractDeposits",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_ContractDeposits_Status",
                    $"\"Status\" IN ('{DepositStatusValues.Collected}', '{DepositStatusValues.Held}', '{DepositStatusValues.Voided}')"
                );
                table.HasCheckConstraint(
                    "CK_ContractDeposits_Method",
                    $"\"Method\" IN ({string.Join(", ", DepositMethod.All.Select(value => $"'{value}'"))})"
                );
                table.HasCheckConstraint("CK_ContractDeposits_Amount", "\"Amount\" > 0");
                table.HasCheckConstraint(
                    "CK_ContractDeposits_BankReference",
                    "\"Method\" <> 'bank_transfer' OR (\"Reference\" IS NOT NULL AND length(btrim(\"Reference\")) > 0)"
                );
                // A voided record keeps who, when and why; no other record has them.
                table.HasCheckConstraint(
                    "CK_ContractDeposits_Void",
                    "(\"Status\" = 'voided' AND \"VoidReason\" IS NOT NULL AND length(btrim(\"VoidReason\")) > 0 AND \"VoidedAt\" IS NOT NULL AND \"VoidedBy\" IS NOT NULL) OR (\"Status\" <> 'voided' AND \"VoidReason\" IS NULL AND \"VoidedAt\" IS NULL AND \"VoidedBy\" IS NULL)"
                );
            }
        );
        builder.HasKey(deposit => deposit.Id);
        builder
            .HasOne<Contract>()
            .WithMany()
            .HasForeignKey(deposit => deposit.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ContractDeposits_Contracts_ContractId");
        builder.Property(deposit => deposit.Method).HasMaxLength(16).IsRequired();
        builder
            .Property(deposit => deposit.Reference)
            .HasMaxLength(ContractDeposit.ReferenceMaxLength);
        builder
            .Property(deposit => deposit.VoidReason)
            .HasMaxLength(ContractDeposit.VoidReasonMaxLength);
        builder
            .Property(deposit => deposit.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => DepositStatusExtensions.FromCanonicalValue(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        // At most one deposit that is not voided per Contract.
        builder
            .HasIndex(deposit => deposit.ContractId)
            .IsUnique()
            .HasFilter("\"Status\" <> 'voided'")
            .HasDatabaseName(DatabaseConstraintNames.DepositOnePerContract);
        builder.HasIndex(deposit => new { deposit.Status, deposit.CollectedOn });
    }
}
