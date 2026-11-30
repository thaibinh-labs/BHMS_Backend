using BHMS_Backend.Application.Billing.Meters;
using BHMS_Backend.Application.Billing.Periods;
using BHMS_Backend.Application.Billing.Readings;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Billing;

internal sealed class MeterConfiguration : IEntityTypeConfiguration<Meter>
{
    public void Configure(EntityTypeBuilder<Meter> builder)
    {
        builder.ToTable(
            "Meters",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Meters_Status",
                    $"\"Status\" IN ({Values(MeterStatusValues.All)})"
                );
                table.HasCheckConstraint(
                    "CK_Meters_Utility",
                    $"\"Utility\" IN ({Values(UtilityTypeValues.All)})"
                );
                table.HasCheckConstraint(
                    "CK_Meters_Kind",
                    $"\"Kind\" IN ({Values(MeterKindValues.All)})"
                );
                table.HasCheckConstraint(
                    "CK_Meters_Code_NotBlank",
                    "length(btrim(\"Code\")) > 0 AND length(btrim(\"NormalizedCode\")) > 0"
                );
            }
        );
        builder.HasKey(meter => meter.Id);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(meter => meter.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Meters_Properties_PropertyId");
        builder
            .HasOne<Meter>()
            .WithMany()
            .HasForeignKey(meter => meter.ReplacesMeterId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Meters_Meters_ReplacesMeterId");
        builder
            .Property(meter => meter.Code)
            .HasConversion(code => code.Value, value => BusinessCode.Create(value))
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder
            .Property(meter => meter.NormalizedCode)
            .HasMaxLength(BusinessCode.MaxLength)
            .IsRequired();
        builder.Property(meter => meter.Serial).HasMaxLength(Meter.SerialMaxLength);
        builder.Property(meter => meter.NormalizedSerial).HasMaxLength(Meter.SerialMaxLength);
        builder.Property(meter => meter.Note).HasMaxLength(Meter.NoteMaxLength);
        builder
            .Property(meter => meter.Utility)
            .HasConversion(
                utility => utility.ToCanonicalValue(),
                value => MeterValueExtensions.ParseUtility(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder
            .Property(meter => meter.Kind)
            .HasConversion(
                kind => kind.ToCanonicalValue(),
                value => MeterValueExtensions.ParseKind(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder
            .Property(meter => meter.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => MeterValueExtensions.ParseStatus(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(meter => meter.Version).IsRowVersion();
        builder
            .HasMany(meter => meter.Rooms)
            .WithOne()
            .HasForeignKey(room => room.MeterId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_MeterRooms_Meters_MeterId");
        builder
            .HasIndex(meter => new { meter.PropertyId, meter.NormalizedCode })
            .IsUnique()
            .HasDatabaseName(MeterConstraintNames.CodeUnique);
        builder
            .HasIndex(meter => new { meter.PropertyId, meter.NormalizedSerial })
            .IsUnique()
            .HasFilter($"\"Status\" = '{StatusValues.Active}' AND \"NormalizedSerial\" IS NOT NULL")
            .HasDatabaseName(MeterConstraintNames.ActiveSerialUnique);
        builder
            .HasIndex(meter => meter.ReplacesMeterId)
            .IsUnique()
            .HasDatabaseName("UX_Meters_ReplacesMeterId");
    }

    private static string Values(IEnumerable<string> values) =>
        string.Join(", ", values.Select(value => $"'{value}'"));
}

internal sealed class MeterRoomConfiguration : IEntityTypeConfiguration<MeterRoom>
{
    public void Configure(EntityTypeBuilder<MeterRoom> builder)
    {
        builder.ToTable("MeterRooms");
        builder.HasKey(room => new { room.MeterId, room.RoomId });
        builder
            .HasOne<Room>()
            .WithMany()
            .HasForeignKey(room => room.RoomId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_MeterRooms_Rooms_RoomId");
        builder
            .Property(room => room.Utility)
            .HasConversion(
                utility => utility.ToCanonicalValue(),
                value => MeterValueExtensions.ParseUtility(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder
            .Property(room => room.Kind)
            .HasConversion(
                kind => kind.ToCanonicalValue(),
                value => MeterValueExtensions.ParseKind(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        // One active Room Meter and one active master Meter per utility for each Room.
        builder
            .HasIndex(room => new
            {
                room.RoomId,
                room.Utility,
                room.Kind,
            })
            .IsUnique()
            .HasFilter("\"IsActive\"")
            .HasDatabaseName(MeterConstraintNames.ActiveRoomMeterUnique);
    }
}

internal sealed class MeterReadingConfiguration : IEntityTypeConfiguration<MeterReading>
{
    public void Configure(EntityTypeBuilder<MeterReading> builder)
    {
        builder.ToTable(
            "MeterReadings",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_MeterReadings_Context",
                    $"\"Context\" IN ({string.Join(", ", ReadingContextValues.All.Select(value => $"'{value}'"))})"
                );
                table.HasCheckConstraint(
                    "CK_MeterReadings_Status",
                    $"\"Status\" IN ({string.Join(", ", ReadingStatusValues.All.Select(value => $"'{value}'"))})"
                );
                table.HasCheckConstraint("CK_MeterReadings_Value", "\"Value\" >= 0");
            }
        );
        builder.HasKey(reading => reading.Id);
        builder
            .HasOne<Meter>()
            .WithMany()
            .HasForeignKey(reading => reading.MeterId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_MeterReadings_Meters_MeterId");
        builder
            .Property(reading => reading.Context)
            .HasConversion(
                context => context.ToCanonicalValue(),
                value => MeterValueExtensions.ParseContext(value)
            )
            .HasMaxLength(32)
            .IsRequired();
        builder
            .Property(reading => reading.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => MeterValueExtensions.ParseReadingStatus(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(reading => reading.Reason).HasMaxLength(MeterReading.ReasonMaxLength);
        builder
            .HasOne<BillingPeriod>()
            .WithMany()
            .HasForeignKey(reading => reading.BillingPeriodId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_MeterReadings_BillingPeriods_BillingPeriodId");
        builder
            .HasOne<Contract>()
            .WithMany()
            .HasForeignKey(reading => reading.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_MeterReadings_Contracts_ContractId");
        builder.HasIndex(reading => new
        {
            reading.MeterId,
            reading.Status,
            reading.ReadingDate,
        });
        // One official periodic reading per Meter and period.
        builder
            .HasIndex(reading => new { reading.MeterId, reading.BillingPeriodId })
            .IsUnique()
            .HasFilter(
                $"\"Context\" = '{ReadingContextValues.Periodic}' AND \"Status\" = '{ReadingStatusValues.Official}'"
            )
            .HasDatabaseName(ReadingConstraintNames.OnePeriodicPerPeriod);
    }
}

internal sealed class BillingPeriodConfiguration : IEntityTypeConfiguration<BillingPeriod>
{
    public void Configure(EntityTypeBuilder<BillingPeriod> builder)
    {
        builder.ToTable(
            "BillingPeriods",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_BillingPeriods_Status",
                    $"\"Status\" IN ({string.Join(", ", BillingPeriodStatusValues.All.Select(value => $"'{value}'"))})"
                );
                table.HasCheckConstraint(
                    "CK_BillingPeriods_Dates",
                    "\"EndDate\" >= \"StartDate\" AND \"Code\" = to_char(\"StartDate\", 'YYYY-MM')"
                );
            }
        );
        builder.HasKey(period => period.Id);
        builder
            .HasOne<Property>()
            .WithMany()
            .HasForeignKey(period => period.PropertyId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_BillingPeriods_Properties_PropertyId");
        builder.Property(period => period.Code).HasMaxLength(BillingPeriod.CodeLength).IsRequired();
        builder
            .Property(period => period.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => BillingPeriodStatusValues.Parse(value)
            )
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(period => period.Version).IsRowVersion();
        builder.Ignore(period => period.ReadingWindowStart);
        builder.Ignore(period => period.ReadingWindowEnd);
        builder
            .HasIndex(period => new { period.PropertyId, period.Code })
            .IsUnique()
            .HasDatabaseName(BillingPeriodConstraintNames.CodeUnique);
    }
}
