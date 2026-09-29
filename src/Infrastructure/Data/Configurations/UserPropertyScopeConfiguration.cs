using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations;

internal sealed class UserPropertyScopeConfiguration : IEntityTypeConfiguration<UserPropertyScope>
{
    public void Configure(EntityTypeBuilder<UserPropertyScope> builder)
    {
        builder.ToTable("UserPropertyScopes");
        builder.HasKey(scope => new { scope.UserId, scope.PropertyId });
        builder.Property(scope => scope.IsActive).IsRequired();
        builder.Property(scope => scope.CreatedAtUtc).IsRequired();
        builder.Property(scope => scope.CreatedByUserId).IsRequired();
        builder.Property(scope => scope.LastModifiedAtUtc).IsRequired();
        builder.Property(scope => scope.LastModifiedByUserId).IsRequired();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(scope => scope.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BHMS_Backend.Domain.Properties.Property>()
            .WithMany()
            .HasForeignKey(scope => scope.PropertyId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(scope => new { scope.PropertyId, scope.IsActive });
    }
}
