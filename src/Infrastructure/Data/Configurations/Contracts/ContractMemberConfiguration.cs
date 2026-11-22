using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Contracts;

internal sealed class ContractMemberConfiguration : IEntityTypeConfiguration<ContractMember>
{
    public void Configure(EntityTypeBuilder<ContractMember> builder)
    {
        builder.ToTable(
            "ContractMembers",
            table =>
                table.HasCheckConstraint(
                    "CK_ContractMembers_Role",
                    $"\"Role\" IN ({string.Join(", ", ContractMemberRole.All.Select(value => $"'{value}'"))})"
                )
        );
        builder.HasKey(member => member.Id);
        builder.Ignore(member => member.IsPrimary);
        builder.Property(member => member.Role).HasMaxLength(32).IsRequired();
        builder
            .HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(member => member.TenantId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ContractMembers_Tenants_TenantId");
        // A Tenant holds one role per Contract.
        builder
            .HasIndex(member => new { member.ContractId, member.TenantId })
            .IsUnique()
            .HasDatabaseName("UX_ContractMembers_ContractId_TenantId");
        // Exactly one primary holder per Contract (BR-OCC-001).
        builder
            .HasIndex(member => member.ContractId)
            .IsUnique()
            .HasFilter("\"Role\" = 'primary_contract_holder'")
            .HasDatabaseName("UX_ContractMembers_ContractId_Primary");
        builder.HasIndex(member => member.TenantId);
    }
}
