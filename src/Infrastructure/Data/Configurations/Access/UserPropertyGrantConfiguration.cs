using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Access;

internal sealed class UserPropertyGrantConfiguration : IEntityTypeConfiguration<UserPropertyGrant>
{
    public void Configure(EntityTypeBuilder<UserPropertyGrant> builder)
    {
        builder.HasKey(grant => new
        {
            grant.UserId,
            grant.PropertyId,
            grant.CapabilityKey,
        });
        builder.Property(grant => grant.CapabilityKey).HasMaxLength(128);
        builder
            .HasOne<UserPropertyScope>()
            .WithMany()
            .HasForeignKey(grant => new { grant.UserId, grant.PropertyId })
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<PermissionDefinition>()
            .WithMany()
            .HasForeignKey(grant => grant.CapabilityKey)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
