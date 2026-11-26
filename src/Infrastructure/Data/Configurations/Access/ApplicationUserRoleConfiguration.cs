using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Access;

internal sealed class ApplicationUserRoleConfiguration
    : IEntityTypeConfiguration<ApplicationUserRole>
{
    public void Configure(EntityTypeBuilder<ApplicationUserRole> builder)
    {
        builder.Property(userRole => userRole.IsActive).HasDefaultValue(true);
    }
}
