using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations;

internal sealed class ApplicationRoleConfiguration : IEntityTypeConfiguration<ApplicationRole>
{
    public void Configure(EntityTypeBuilder<ApplicationRole> builder)
    {
        builder.Property(role => role.IsActive).HasDefaultValue(true);
        builder.Property(role => role.IsDefault).HasDefaultValue(false);
        builder.Property(role => role.IsProtected).HasDefaultValue(false);
    }
}
