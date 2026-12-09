using BHMS_Backend.Application.Invoices;
using BHMS_Backend.Domain.Invoices;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Invoices;

public sealed class InvoiceMappingTests
{
    private static readonly DateOnly s_month = new(2026, 11, 1);

    [Test]
    public void A_rent_line_reads_its_pascal_case_breakdown()
    {
        var line = InvoiceLine.Rent(
            Guid.NewGuid(),
            s_month,
            3_000_000,
            1_000_000,
            "{\"ChargeableDays\":10,\"DaysInMonth\":30,\"OccupantDays\":0}"
        );

        var dto = line.ToDto();

        dto.ChargeableDays.ShouldBe(10);
        dto.DaysInMonth.ShouldBe(30);
    }

    [Test]
    public void An_arrears_line_reads_the_camel_case_breakdown_of_its_charge()
    {
        var line = InvoiceLine.Arrears(
            new(
                Guid.NewGuid(),
                s_month,
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                "fixed",
                1,
                null,
                500_000,
                "{\"chargeableDays\":20,\"daysInMonth\":30,\"occupantDays\":40,\"segments\":[]}"
            ),
            "Wifi"
        );

        var dto = line.ToDto();

        dto.ChargeableDays.ShouldBe(20);
        dto.DaysInMonth.ShouldBe(30);
        dto.OccupantDays.ShouldBe(40);
    }

    [Test]
    public void A_line_with_unreadable_breakdown_has_no_days()
    {
        var line = InvoiceLine.Rent(Guid.NewGuid(), s_month, 1, 1, "not json");

        line.ToDto().ChargeableDays.ShouldBeNull();
    }
}
