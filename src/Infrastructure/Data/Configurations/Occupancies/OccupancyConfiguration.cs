using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Occupancies;

internal sealed class OccupancyConfiguration : IEntityTypeConfiguration<Occupancy>
{
    public void Configure(EntityTypeBuilder<Occupancy> builder)
    {
        builder.ToTable(
            "Occupancies",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Occupancies_Status",
                    $"\"Status\" IN ('{OccupancyStatusValues.Planned}', '{StatusValues.Active}', '{OccupancyStatusValues.Ended}', '{OccupancyStatusValues.Cancelled}')"
                );
                // A zero-length stay (end equals start) is valid; an end before the start is not.
                table.HasCheckConstraint(
                    "CK_Occupancies_Period",
                    "\"EndDate\" IS NULL OR \"EndDate\" >= \"StartDate\""
                );
                // Planned and active stays are open; an ended stay has its end.
                table.HasCheckConstraint(
                    "CK_Occupancies_EndByStatus",
                    "(\"Status\" IN ('planned', 'active') AND \"EndDate\" IS NULL) OR \"Status\" = 'cancelled' OR (\"Status\" = 'ended' AND \"EndDate\" IS NOT NULL)"
                );
            }
        );
        builder.HasKey(occupancy => occupancy.Id);
        builder
            .Property(occupancy => occupancy.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => OccupancyStatusExtensions.FromCanonicalValue(value)
            )
            .HasMaxLength(32)
            .IsRequired();
        builder
            .HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(occupancy => occupancy.TenantId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Occupancies_Tenants_TenantId");
        // One stay per Tenant and Contract; replans keep the row.
        builder
            .HasIndex(occupancy => new { occupancy.ContractId, occupancy.TenantId })
            .IsUnique()
            .HasDatabaseName("UX_Occupancies_ContractId_TenantId");
        builder.HasIndex(occupancy => new { occupancy.TenantId, occupancy.Status });
    }
}
