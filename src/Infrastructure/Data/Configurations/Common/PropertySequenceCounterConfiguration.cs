using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Common;

internal sealed class PropertySequenceCounterConfiguration
    : IEntityTypeConfiguration<PropertySequenceCounter>
{
    public void Configure(EntityTypeBuilder<PropertySequenceCounter> builder)
    {
        builder.ToTable(
            "PropertySequences",
            table =>
                table.HasCheckConstraint(
                    "CK_PropertySequences_LastSequence",
                    "\"LastSequence\" >= 1"
                )
        );
        builder.HasKey(counter => new { counter.PropertyId, counter.Resource });
        builder
            .Property(counter => counter.Resource)
            .HasMaxLength(PropertySequenceCounter.ResourceMaxLength);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(counter => counter.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_PropertySequences_Properties_PropertyId");
    }
}
