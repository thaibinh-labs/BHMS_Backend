using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Properties;

internal sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("Rooms", table =>
        {
            table.HasCheckConstraint(
                "CK_Rooms_Code_NotBlank",
                "length(btrim(\"Code\")) > 0 AND \"NormalizedCode\" = upper(btrim(\"Code\"))");
            table.HasCheckConstraint(
                "CK_Rooms_TypeLabel_NotBlank",
                "length(btrim(\"TypeLabel\")) > 0 AND \"NormalizedTypeLabel\" = upper(btrim(\"TypeLabel\"))");
            table.HasCheckConstraint(
                "CK_Rooms_Area_Positive",
                "\"Area\" IS NULL OR (\"Area\" > 0 AND \"Area\" <= 99999999.99)");
            table.HasCheckConstraint(
                "CK_Rooms_Rent_VND_NonNegative",
                "\"CurrentRentAmount\" >= 0 AND \"CurrentRentCurrency\" = 'VND'");
            table.HasCheckConstraint("CK_Rooms_Capacity_Minimum", "\"Capacity\" >= 1");
            table.HasCheckConstraint(
                "CK_Rooms_Status",
                "\"Status\" IN ('available', 'pending_move_in', 'occupied', 'inactive')");
            table.HasCheckConstraint(
                "CK_Rooms_Floor_Requires_Building",
                "\"FloorId\" IS NULL OR \"BuildingId\" IS NOT NULL");
        });
        builder.HasKey(x => x.Id);
        builder.HasOne<Property>().WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Building>().WithMany().HasForeignKey(x => new { x.PropertyId, x.BuildingId })
            .HasPrincipalKey(x => new { x.PropertyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Floor>().WithMany().HasForeignKey(x => new { x.PropertyId, x.BuildingId, x.FloorId })
            .HasPrincipalKey(x => new { x.PropertyId, x.BuildingId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.OwnsOne(x => x.Code, code =>
        {
            code.Property(x => x.Value)
                .HasColumnName("Code")
                .HasMaxLength(BusinessCode.MaxLength)
                .IsRequired();
            code.Ignore(x => x.NormalizedValue);
        });
        builder.Property<string>("NormalizedCode")
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder.HasIndex("PropertyId", "NormalizedCode")
            .IsUnique()
            .HasDatabaseName(DatabaseConstraintNames.RoomNormalizedCodeUnique);
        builder.OwnsOne(x => x.CurrentRent, money =>
        {
            money.Property(x => x.Amount)
                .HasColumnName("CurrentRentAmount")
                .IsRequired();
            money.Property(x => x.Currency)
                .HasColumnName("CurrentRentCurrency")
                .HasMaxLength(3)
                .IsRequired();
        });
        builder.Property(x => x.TypeLabel)
            .HasMaxLength(Room.TypeLabelMaxLength)
            .IsRequired();
        builder.Property<string>("NormalizedTypeLabel")
            .HasMaxLength(Room.TypeLabelMaxLength)
            .IsRequired();
        builder.HasIndex(x => new { x.PropertyId, x.BuildingId });
        builder.HasIndex(x => new { x.PropertyId, x.FloorId });
        builder.HasIndex("PropertyId", "NormalizedTypeLabel");
        builder.HasIndex(x => x.Status);
        builder.Property(x => x.Area).HasPrecision(10, 2);
        builder.Property(x => x.Capacity).IsRequired();
        builder.Property(x => x.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                status => RoomStatusExtensions.FromCanonicalValue(status))
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(x => x.Version).IsRowVersion();
    }
}
