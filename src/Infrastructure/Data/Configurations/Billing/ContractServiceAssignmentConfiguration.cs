using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Billing;

internal sealed class ContractServiceAssignmentConfiguration
    : IEntityTypeConfiguration<ContractServiceAssignment>
{
    public void Configure(EntityTypeBuilder<ContractServiceAssignment> builder)
    {
        builder.ToTable(
            "ContractServiceAssignments",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_ContractServiceAssignments_Choice",
                    $"\"Choice\" IN ({Values.Of(ContractServiceAssignment.Choices)})"
                );
                // Only a series choice names a series.
                table.HasCheckConstraint(
                    "CK_ContractServiceAssignments_Series",
                    "(\"Choice\" = 'series') = (\"SeriesId\" IS NOT NULL)"
                );
                table.HasCheckConstraint(
                    "CK_ContractServiceAssignments_StartMonth",
                    "EXTRACT(DAY FROM \"StartMonth\") = 1"
                );
            }
        );
        builder.HasKey(assignment => assignment.Id);
        builder
            .HasOne<Contract>()
            .WithMany()
            .HasForeignKey(assignment => assignment.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ContractServiceAssignments_Contracts_ContractId");
        builder
            .HasOne<ServiceDefinition>()
            .WithMany()
            .HasForeignKey(assignment => assignment.ServiceId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ContractServiceAssignments_Services_ServiceId");
        builder
            .HasOne<ServicePolicySeries>()
            .WithMany()
            .HasForeignKey(assignment => assignment.SeriesId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ContractServiceAssignments_PolicySeries_SeriesId");
        builder
            .Property(assignment => assignment.Choice)
            .HasConversion(
                choice => ContractServiceAssignment.ToCanonicalValue(choice),
                value => ContractServiceAssignment.ParseChoice(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder
            .Property(assignment => assignment.Reason)
            .HasMaxLength(ContractServiceAssignment.ReasonMaxLength)
            .IsRequired();
        builder.HasIndex(assignment => new
        {
            assignment.ContractId,
            assignment.ServiceId,
            assignment.StartMonth,
        });
    }
}
