using BHMS_Backend.Application.Invoices;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data.Configurations.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Invoices;

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable(
            "Invoices",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Invoices_Status",
                    $"\"Status\" IN ({Values.Of(InvoiceValues.Statuses)})"
                );
                table.HasCheckConstraint(
                    "CK_Invoices_Issued",
                    "\"Status\" <> 'issued' OR (\"Code\" IS NOT NULL AND \"IssueDate\" IS NOT NULL AND \"OriginalTotal\" > 0)"
                );
            }
        );
        builder.HasKey(invoice => invoice.Id);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(invoice => invoice.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Invoices_Properties_PropertyId");
        builder
            .HasOne<Contract>()
            .WithMany()
            .HasForeignKey(invoice => invoice.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Invoices_Contracts_ContractId");
        builder
            .HasMany(invoice => invoice.Lines)
            .WithOne()
            .HasForeignKey(line => line.InvoiceId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_InvoiceLines_Invoices_InvoiceId");
        builder
            .Navigation(invoice => invoice.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder
            .Property(invoice => invoice.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => InvoiceValues.ParseStatus(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(invoice => invoice.Code).HasMaxLength(64);
        builder.Property(invoice => invoice.Note).HasMaxLength(Invoice.NoteMaxLength);
        builder
            .Property(invoice => invoice.CancelReason)
            .HasMaxLength(Invoice.CancelReasonMaxLength);
        builder
            .Property(invoice => invoice.ContractCode)
            .HasMaxLength(Contract.CodeMaxLength)
            .IsRequired();
        builder.Property(invoice => invoice.RoomCode).HasMaxLength(64).IsRequired();
        builder
            .Property(invoice => invoice.NormalizedCode)
            .HasComputedColumnSql("upper(\"Code\")", stored: true);
        builder
            .Property(invoice => invoice.NormalizedContractCode)
            .HasComputedColumnSql("upper(\"ContractCode\")", stored: true);
        builder
            .Property(invoice => invoice.NormalizedRoomCode)
            .HasComputedColumnSql("upper(\"RoomCode\")", stored: true);
        foreach (
            var code in new[] { "NormalizedCode", "NormalizedContractCode", "NormalizedRoomCode" }
        )
        {
            builder.HasIndex(code).HasMethod("gin").HasOperators("gin_trgm_ops");
        }
        builder.Property(invoice => invoice.RecipientName).HasMaxLength(200).IsRequired();
        builder.Property(invoice => invoice.RecipientPhone).HasMaxLength(64);
        builder.Property(invoice => invoice.RecipientEmail).HasMaxLength(320);
        builder.Property(invoice => invoice.Version).IsRowVersion();
        builder.Ignore(invoice => invoice.Total);
        builder.Ignore(invoice => invoice.AdjustedTotal);
        // One non-cancelled base invoice per Contract and month.
        builder
            .HasIndex(invoice => new { invoice.ContractId, invoice.Month })
            .IsUnique()
            .HasFilter("\"Status\" <> 'cancelled' AND NOT \"IsSettlement\"")
            .HasDatabaseName(InvoiceConstraintNames.MonthUnique);
        // One non-cancelled settlement invoice per Contract.
        builder
            .HasIndex(invoice => invoice.ContractId)
            .IsUnique()
            .HasFilter("\"Status\" <> 'cancelled' AND \"IsSettlement\"")
            .HasDatabaseName(InvoiceConstraintNames.SettlementUnique);
        builder
            .HasIndex(invoice => new { invoice.PropertyId, invoice.CodeSequence })
            .IsUnique()
            .HasFilter("\"CodeSequence\" IS NOT NULL")
            .HasDatabaseName(InvoiceConstraintNames.CodeUnique);
        builder.HasIndex(invoice => new { invoice.PropertyId, invoice.Month });
        builder.HasIndex(invoice => new { invoice.PropertyId, invoice.DueDate });
        builder.HasIndex(invoice => invoice.RoomId);
    }
}

internal sealed class InvoiceLineConfiguration : IEntityTypeConfiguration<InvoiceLine>
{
    public void Configure(EntityTypeBuilder<InvoiceLine> builder)
    {
        builder.ToTable(
            "InvoiceLines",
            table =>
                table.HasCheckConstraint(
                    "CK_InvoiceLines_Kind",
                    $"\"Kind\" IN ({Values.Of(InvoiceValues.LineKinds)})"
                )
        );
        builder.HasKey(line => line.Id);
        builder
            .Property(line => line.Kind)
            .HasConversion(
                kind => kind.ToCanonicalValue(),
                value => InvoiceValues.ParseLineKind(value)
            )
            .HasMaxLength(24)
            .IsRequired();
        builder.Property(line => line.Label).HasMaxLength(InvoiceLine.LabelMaxLength);
        builder.Property(line => line.Method).HasMaxLength(32);
        builder.Property(line => line.Description).HasMaxLength(InvoiceLine.DescriptionMaxLength);
        builder.Property(line => line.Reason).HasMaxLength(InvoiceLine.ReasonMaxLength);
        builder.Property(line => line.Breakdown).HasColumnType("jsonb");
        builder.Property(line => line.SourceKey).HasMaxLength(160);
        // A source sits on at most one draft or issued invoice.
        builder
            .HasIndex(line => line.SourceKey)
            .IsUnique()
            .HasFilter("\"IsSourceActive\" AND \"SourceKey\" IS NOT NULL")
            .HasDatabaseName(InvoiceConstraintNames.SourceUnique);
        builder.HasIndex(line => line.InvoiceId);
        builder.HasIndex(line => line.PolicyVersionId);
        builder.HasIndex(line => new { line.SeriesId, line.Month });
    }
}

internal sealed class InvoiceAdjustmentConfiguration : IEntityTypeConfiguration<InvoiceAdjustment>
{
    public void Configure(EntityTypeBuilder<InvoiceAdjustment> builder)
    {
        builder.ToTable(
            "InvoiceAdjustments",
            table => table.HasCheckConstraint("CK_InvoiceAdjustments_Amount", "\"Amount\" <> 0")
        );
        builder.HasKey(adjustment => adjustment.Id);
        builder
            .HasOne<Invoice>()
            .WithMany()
            .HasForeignKey(adjustment => adjustment.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_InvoiceAdjustments_Invoices_InvoiceId");
        builder
            .Property(adjustment => adjustment.Description)
            .HasMaxLength(InvoiceAdjustment.DescriptionMaxLength)
            .IsRequired();
        builder
            .Property(adjustment => adjustment.Reason)
            .HasMaxLength(InvoiceAdjustment.ReasonMaxLength)
            .IsRequired();
        builder.HasIndex(adjustment => adjustment.InvoiceId);
    }
}
