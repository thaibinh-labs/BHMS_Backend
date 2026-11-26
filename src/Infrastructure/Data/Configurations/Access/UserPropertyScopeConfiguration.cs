using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Access;

internal sealed class UserPropertyScopeConfiguration : IEntityTypeConfiguration<UserPropertyScope>
{
    public void Configure(EntityTypeBuilder<UserPropertyScope> builder)
    {
        builder.ToTable("UserPropertyScopes");
        builder.HasKey(scope => new { scope.UserId, scope.PropertyId });
        builder.Property(scope => scope.RoleId).IsRequired();
        builder
            .HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(scope => scope.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(scope => scope.PropertyId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ApplicationRole>()
            .WithMany()
            .HasForeignKey(scope => scope.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(scope => new { scope.PropertyId, scope.IsActive });
    }
}
