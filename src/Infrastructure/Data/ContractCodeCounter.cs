using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data;

/// <summary>
/// Last Contract sequence handed out for a Property. It only ever increases, so a code is never
/// reused, not even after a cancelled draft. The row is changed by one atomic upsert, not by EF.
/// </summary>
internal sealed class ContractCodeCounter
{
    public Guid PropertyId { get; set; }
    public int LastSequence { get; set; }
}

internal sealed class ContractCodeCounterConfiguration
    : IEntityTypeConfiguration<ContractCodeCounter>
{
    public void Configure(EntityTypeBuilder<ContractCodeCounter> builder)
    {
        builder.ToTable(
            "ContractCodeCounters",
            table =>
                table.HasCheckConstraint(
                    "CK_ContractCodeCounters_LastSequence",
                    "\"LastSequence\" >= 1"
                )
        );
        builder.HasKey(counter => counter.PropertyId);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(counter => counter.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ContractCodeCounters_Properties_PropertyId");
    }
}
