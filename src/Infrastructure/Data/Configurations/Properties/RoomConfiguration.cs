using BHMS_Backend.Application.Properties;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Properties;

internal sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable(
            "Rooms",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Rooms_Status",
                    $"\"Status\" IN ('{RoomStatusValues.Available}', '{RoomStatusValues.PendingMoveIn}', '{RoomStatusValues.Occupied}', '{StatusValues.Inactive}')"
                );
                table.HasCheckConstraint(
                    "CK_Rooms_Code_NotBlank",
                    "length(btrim(\"Code\")) > 0 AND length(btrim(\"NormalizedCode\")) > 0"
                );
                table.HasCheckConstraint(
                    "CK_Rooms_TypeLabel_NotBlank",
                    "length(btrim(\"TypeLabel\")) > 0"
                );
                table.HasCheckConstraint("CK_Rooms_Capacity", "\"Capacity\" >= 1");
                table.HasCheckConstraint(
                    "CK_Rooms_CurrentRentalAmount",
                    "\"CurrentRentalAmount\" >= 0"
                );
                table.HasCheckConstraint("CK_Rooms_Area", "\"Area\" IS NULL OR \"Area\" > 0");
                table.HasCheckConstraint(
                    "CK_Rooms_LocationPair",
                    "(\"BuildingId\" IS NULL) = (\"FloorId\" IS NULL)"
                );
            }
        );
        builder.HasKey(room => room.Id);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(room => room.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Rooms_Properties_PropertyId");
        builder
            .HasOne<Building>()
            .WithMany()
            .HasForeignKey(room => new { room.PropertyId, room.BuildingId })
            .HasPrincipalKey(building => new { building.PropertyId, building.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Rooms_Buildings_PropertyId_BuildingId");
        builder
            .HasOne<Floor>()
            .WithMany()
            .HasForeignKey(room => new
            {
                room.PropertyId,
                room.BuildingId,
                room.FloorId,
            })
            .HasPrincipalKey(floor => new
            {
                floor.PropertyId,
                floor.BuildingId,
                floor.Id,
            })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Rooms_Floors_PropertyId_BuildingId_FloorId");
        builder
            .Property(room => room.Code)
            .HasConversion(code => code.Value, value => BusinessCode.Create(value))
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder
            .Property(room => room.NormalizedCode)
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder.Property(room => room.TypeLabel).HasMaxLength(Room.TypeLabelMaxLength).IsRequired();
        builder.Property(room => room.Area).HasPrecision(Room.AreaPrecision, Room.AreaScale);
        builder
            .Property(room => room.CurrentRentalPrice)
            .HasConversion(price => price.Amount, value => Money.Create(value, CurrencyCodes.Vnd))
            .HasColumnName("CurrentRentalAmount")
            .IsRequired();
        builder
            .Property(room => room.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => RoomStatusExtensions.FromCanonicalValue(value)
            )
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(room => room.Version).IsRowVersion();
        builder
            .HasIndex(room => room.NormalizedCode, "IX_Rooms_NormalizedCode_Trigram")
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops");
        builder
            .HasIndex(room => new { room.PropertyId, room.NormalizedCode })
            .IsUnique()
            .HasDatabaseName(PropertyConstraintNames.RoomNormalizedCodeUnique);
        builder.HasIndex(room => new
        {
            room.PropertyId,
            room.Status,
            room.NormalizedCode,
            room.Id,
        });
        builder.HasIndex(room => new
        {
            room.PropertyId,
            room.BuildingId,
            room.FloorId,
        });
        builder.HasIndex(room => new { room.PropertyId, room.TypeLabel });
    }
}
