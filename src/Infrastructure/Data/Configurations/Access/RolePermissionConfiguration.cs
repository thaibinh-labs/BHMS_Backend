using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Access;

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("RolePermissions");
        builder.HasKey(rolePermission => new
        {
            rolePermission.RoleId,
            rolePermission.PermissionKey,
        });
        builder.Property(rolePermission => rolePermission.PermissionKey).HasMaxLength(128);
        builder.Property(rolePermission => rolePermission.IsActive).HasDefaultValue(true);
        builder
            .HasOne(rolePermission => rolePermission.Role)
            .WithMany()
            .HasForeignKey(rolePermission => rolePermission.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(rolePermission => rolePermission.Permission)
            .WithMany()
            .HasForeignKey(rolePermission => rolePermission.PermissionKey)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(rolePermission => rolePermission.PermissionKey);
    }
}
