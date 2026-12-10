using BHMS_Backend.Application.Payments;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Payments;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data.Configurations.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Payments;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable(
            "Payments",
            table =>
            {
                table.HasCheckConstraint("CK_Payments_Amount", "\"Amount\" > 0");
                table.HasCheckConstraint(
                    "CK_Payments_Method",
                    $"\"Method\" IN ({Values.Of(PaymentValues.Methods)})"
                );
            }
        );
        builder.HasKey(payment => payment.Id);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(payment => payment.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Payments_Properties_PropertyId");
        builder
            .HasOne<Contract>()
            .WithMany()
            .HasForeignKey(payment => payment.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Payments_Contracts_ContractId");
        builder
            .HasMany(payment => payment.Allocations)
            .WithOne()
            .HasForeignKey(allocation => allocation.PaymentId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_PaymentAllocations_Payments_PaymentId");
        builder
            .Navigation(payment => payment.Allocations)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder
            .HasMany(payment => payment.Refunds)
            .WithOne()
            .HasForeignKey(refund => refund.PaymentId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_PaymentRefunds_Payments_PaymentId");
        builder
            .Navigation(payment => payment.Refunds)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder
            .HasOne<Payment>()
            .WithMany()
            .HasForeignKey(payment => payment.ReplacesPaymentId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Payments_Payments_ReplacesPaymentId");
        builder
            .Property(payment => payment.VoidReason)
            .HasMaxLength(PaymentAllocation.ReasonMaxLength);
        builder.Ignore(payment => payment.IsVoided);
        builder.Ignore(payment => payment.ActiveAllocations);
        builder.Ignore(payment => payment.Refunded);
        builder.Ignore(payment => payment.Allocated);
        builder.Ignore(payment => payment.Unallocated);
        builder.Property(payment => payment.Code).HasMaxLength(64).IsRequired();
        builder
            .Property(payment => payment.Method)
            .HasConversion(
                method => method.ToCanonicalValue(),
                value => PaymentValues.ParseMethod(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(payment => payment.Reference).HasMaxLength(Payment.ReferenceMaxLength);
        builder.Property(payment => payment.Note).HasMaxLength(Payment.NoteMaxLength);
        builder.Property(payment => payment.Version).IsRowVersion();
        builder
            .HasIndex(payment => new { payment.PropertyId, payment.CodeSequence })
            .IsUnique()
            .HasDatabaseName(PaymentConstraintNames.CodeUnique);
        builder.HasIndex(payment => new { payment.PropertyId, payment.PaymentDate });
        builder.HasIndex(payment => payment.ContractId);
        builder.HasIndex(payment => payment.ReplacesPaymentId);
    }
}

internal sealed class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> builder)
    {
        builder.ToTable(
            "PaymentAllocations",
            table => table.HasCheckConstraint("CK_PaymentAllocations_Amount", "\"Amount\" <> 0")
        );
        builder.HasKey(allocation => allocation.Id);
        builder
            .HasOne<Invoice>()
            .WithMany()
            .HasForeignKey(allocation => allocation.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_PaymentAllocations_Invoices_InvoiceId");
        builder
            .HasOne<PaymentAllocation>()
            .WithMany()
            .HasForeignKey(allocation => allocation.ReversesAllocationId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_PaymentAllocations_PaymentAllocations_ReversesAllocationId");
        builder
            .Property(allocation => allocation.Reason)
            .HasMaxLength(PaymentAllocation.ReasonMaxLength);
        // An allocation is reversed at most once.
        builder
            .HasIndex(allocation => allocation.ReversesAllocationId)
            .IsUnique()
            .HasFilter("\"ReversesAllocationId\" IS NOT NULL");
        builder
            .HasIndex(allocation => allocation.InvoiceId)
            .IncludeProperties(allocation => allocation.Amount);
        builder
            .HasIndex(allocation => allocation.PaymentId)
            .IncludeProperties(allocation => allocation.Amount);
    }
}

internal sealed class PaymentRefundConfiguration : IEntityTypeConfiguration<PaymentRefund>
{
    public void Configure(EntityTypeBuilder<PaymentRefund> builder)
    {
        builder.ToTable(
            "PaymentRefunds",
            table =>
            {
                table.HasCheckConstraint("CK_PaymentRefunds_Amount", "\"Amount\" > 0");
                table.HasCheckConstraint(
                    "CK_PaymentRefunds_Method",
                    $"\"Method\" IN ({Values.Of(PaymentValues.Methods)})"
                );
            }
        );
        builder.HasKey(refund => refund.Id);
        builder
            .Property(refund => refund.Method)
            .HasConversion(
                method => method.ToCanonicalValue(),
                value => PaymentValues.ParseMethod(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(refund => refund.Reference).HasMaxLength(Payment.ReferenceMaxLength);
        builder
            .Property(refund => refund.Reason)
            .HasMaxLength(PaymentRefund.ReasonMaxLength)
            .IsRequired();
        builder.HasIndex(refund => refund.PaymentId);
    }
}
