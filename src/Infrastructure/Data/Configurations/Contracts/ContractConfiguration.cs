using BHMS_Backend.Application.Contracts;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Contracts;

internal sealed class ContractConfiguration : IEntityTypeConfiguration<Contract>
{
    public void Configure(EntityTypeBuilder<Contract> builder)
    {
        builder.ToTable(
            "Contracts",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Contracts_Status",
                    $"\"Status\" IN ('{ContractStatusValues.Draft}', '{ContractStatusValues.PendingSignature}', '{StatusValues.Active}', '{ContractStatusValues.Ended}', '{ContractStatusValues.Cancelled}')"
                );
                table.HasCheckConstraint("CK_Contracts_RentAmount", "\"RentAmount\" >= 0");
                table.HasCheckConstraint(
                    "CK_Contracts_AgreedDepositAmount",
                    "\"AgreedDepositAmount\" IS NULL OR \"AgreedDepositAmount\" >= 0"
                );
                table.HasCheckConstraint(
                    "CK_Contracts_BillingDay",
                    $"\"BillingDay\" IS NULL OR \"BillingDay\" BETWEEN {ContractTerms.MinimumBillingDay} AND {ContractTerms.MaximumBillingDay}"
                );
                table.HasCheckConstraint(
                    "CK_Contracts_ChargeStartBasis",
                    $"\"ChargeStartBasis\" IS NULL OR \"ChargeStartBasis\" IN ({string.Join(", ", ChargeStartBasis.All.Select(value => $"'{value}'"))})"
                );
                table.HasCheckConstraint(
                    "CK_Contracts_PlannedEndDate",
                    "\"PlannedEndDate\" IS NULL OR \"PlannedEndDate\" >= \"StartDate\""
                );
                // Only a draft may lack these; submit and every later state need them.
                table.HasCheckConstraint(
                    "CK_Contracts_TermsComplete",
                    "\"Status\" IN ('draft', 'cancelled') OR (\"BillingDay\" IS NOT NULL AND \"ChargeStartBasis\" IS NOT NULL AND \"AgreedDepositAmount\" IS NOT NULL)"
                );
                table.HasCheckConstraint("CK_Contracts_CodeSequence", "\"CodeSequence\" >= 1");
                // A cancelled Contract keeps who, when and why; no other Contract has them.
                table.HasCheckConstraint(
                    "CK_Contracts_Cancelled",
                    "(\"Status\" = 'cancelled' AND \"CancelReason\" IS NOT NULL AND length(btrim(\"CancelReason\")) > 0 AND \"CancelledAt\" IS NOT NULL AND \"CancelledBy\" IS NOT NULL) OR (\"Status\" <> 'cancelled' AND \"CancelReason\" IS NULL AND \"CancelledAt\" IS NULL AND \"CancelledBy\" IS NULL)"
                );
                // A closed Contract keeps its actual end date, reason, actor and time.
                table.HasCheckConstraint(
                    "CK_Contracts_Closed",
                    "(\"Status\" = 'ended' AND \"ActualEndDate\" IS NOT NULL AND \"ActualEndDate\" >= \"StartDate\" AND \"ClosureReason\" IS NOT NULL AND length(btrim(\"ClosureReason\")) > 0 AND \"ClosedAt\" IS NOT NULL AND \"ClosedBy\" IS NOT NULL) OR (\"Status\" <> 'ended' AND \"ActualEndDate\" IS NULL AND \"ClosureReason\" IS NULL AND \"ClosedAt\" IS NULL AND \"ClosedBy\" IS NULL)"
                );
                // The signed confirmation exists from activation on, and only then.
                table.HasCheckConstraint(
                    "CK_Contracts_Signed",
                    "(\"Status\" IN ('active', 'ended') AND \"SignedOn\" IS NOT NULL AND \"SignedBy\" IS NOT NULL AND \"SignedAt\" IS NOT NULL) OR (\"Status\" IN ('draft', 'pending_signature', 'cancelled') AND \"SignedOn\" IS NULL AND \"SignedBy\" IS NULL AND \"SignedAt\" IS NULL)"
                );
            }
        );
        builder.HasKey(contract => contract.Id);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(contract => contract.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Contracts_Properties_PropertyId");
        builder
            .HasOne<Room>()
            .WithMany()
            .HasForeignKey(contract => contract.RoomId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Contracts_Rooms_RoomId");
        builder
            .Property(contract => contract.Code)
            .HasMaxLength(Contract.CodeMaxLength)
            .IsRequired();
        builder
            .Property(contract => contract.NormalizedCode)
            .HasComputedColumnSql("upper(\"Code\")", stored: true);
        builder
            .HasIndex(contract => contract.NormalizedCode)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops");
        builder
            .Property(contract => contract.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => ContractStatusExtensions.FromCanonicalValue(value)
            )
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(contract => contract.Version).IsRowVersion();
        builder.Property(contract => contract.CancelReason).HasMaxLength(Contract.ReasonMaxLength);
        builder.Property(contract => contract.ClosureReason).HasMaxLength(Contract.ReasonMaxLength);
        builder.Ignore(contract => contract.PrimaryHolder);
        builder.OwnsOne(
            contract => contract.Terms,
            terms =>
            {
                terms.Property(value => value.RentAmount).HasColumnName("RentAmount");
                terms.Property(value => value.BillingDay).HasColumnName("BillingDay");
                terms
                    .Property(value => value.ChargeStartBasis)
                    .HasColumnName("ChargeStartBasis")
                    .HasMaxLength(32);
                terms
                    .Property(value => value.AgreedDepositAmount)
                    .HasColumnName("AgreedDepositAmount");
                terms
                    .Property(value => value.TextTerms)
                    .HasColumnName("TextTerms")
                    .HasMaxLength(ContractTerms.TextTermsMaxLength);
                terms
                    .Property(value => value.Note)
                    .HasColumnName("Note")
                    .HasMaxLength(ContractTerms.NoteMaxLength);
            }
        );
        builder.Navigation(contract => contract.Terms).IsRequired();
        builder
            .HasMany(contract => contract.Members)
            .WithOne()
            .HasForeignKey(member => member.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ContractMembers_Contracts_ContractId");
        builder
            .HasMany(contract => contract.Occupancies)
            .WithOne()
            .HasForeignKey(occupancy => occupancy.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Occupancies_Contracts_ContractId");
        builder
            .HasIndex(contract => contract.Code)
            .IsUnique()
            .HasDatabaseName(ContractConstraintNames.ContractCodeUnique);
        builder
            .HasIndex(contract => new { contract.PropertyId, contract.CodeSequence })
            .IsUnique()
            .HasDatabaseName("UX_Contracts_PropertyId_CodeSequence");
        builder.HasIndex(contract => new
        {
            contract.PropertyId,
            contract.Status,
            contract.StartDate,
        });
        builder.HasIndex(contract => new { contract.RoomId, contract.Status });
        // One active Contract per Room. With the expected-status check on the
        // Room, this index decides a race between two activations.
        builder
            .HasIndex(contract => contract.RoomId)
            .IsUnique()
            .HasFilter("\"Status\" = 'active'")
            .HasDatabaseName(ContractConstraintNames.ContractOneActivePerRoom);
    }
}
