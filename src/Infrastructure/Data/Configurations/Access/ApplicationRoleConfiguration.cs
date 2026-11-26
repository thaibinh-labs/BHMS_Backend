using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Access;

internal sealed class ApplicationRoleConfiguration : IEntityTypeConfiguration<ApplicationRole>
{
    public void Configure(EntityTypeBuilder<ApplicationRole> builder)
    {
        builder
            .Property(role => role.DisplayName)
            .HasMaxLength(IdentityStorageLimits.RoleDisplayNameMaxLength);
        builder
            .Property(role => role.AccessVersion)
            .HasDefaultValueSql("gen_random_uuid()")
            .IsConcurrencyToken();
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(role => role.PropertyId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(role => role.IsActive).HasDefaultValue(true);
        builder.Property(role => role.IsDefault).HasDefaultValue(false);
        builder.Property(role => role.IsProtected).HasDefaultValue(false);
    }
}
