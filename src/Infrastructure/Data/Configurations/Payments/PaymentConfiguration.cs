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
    }
}

internal sealed class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> builder)
    {
        builder.ToTable(
            "PaymentAllocations",
            table => table.HasCheckConstraint("CK_PaymentAllocations_Amount", "\"Amount\" > 0")
        );
        builder.HasKey(allocation => allocation.Id);
        builder
            .HasOne<Invoice>()
            .WithMany()
            .HasForeignKey(allocation => allocation.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_PaymentAllocations_Invoices_InvoiceId");
        builder.HasIndex(allocation => allocation.InvoiceId);
        builder.HasIndex(allocation => allocation.PaymentId);
    }
}
