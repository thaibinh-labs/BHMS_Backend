using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Access;

internal sealed class PermissionDefinitionConfiguration
    : IEntityTypeConfiguration<PermissionDefinition>
{
    public void Configure(EntityTypeBuilder<PermissionDefinition> builder)
    {
        builder.ToTable("PermissionDefinitions");
        builder.HasKey(permission => permission.Key);
        builder.Property(permission => permission.Key).HasMaxLength(128);
        builder.Property(permission => permission.Module).HasMaxLength(64).IsRequired();
        builder.Property(permission => permission.Action).HasMaxLength(64).IsRequired();
        builder.Property(permission => permission.Risk).HasMaxLength(32).IsRequired();
        builder.Property(permission => permission.IsActive).HasDefaultValue(true);
        builder.HasIndex(permission => new { permission.Module, permission.Action });
    }
}
