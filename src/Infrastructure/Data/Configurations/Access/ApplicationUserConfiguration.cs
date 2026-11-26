using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Access;

internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder
            .Property(user => user.DisplayName)
            .HasMaxLength(IdentityStorageLimits.UserDisplayNameMaxLength);
        builder
            .Property(user => user.AccessVersion)
            .HasDefaultValueSql("gen_random_uuid()")
            .IsConcurrencyToken();
    }
}
