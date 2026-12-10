using BHMS_Backend.Domain.Billing;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Billing;

public sealed class PrepaidCalculatorTests
{
    private static readonly Guid s_property = Guid.NewGuid();
    private static readonly DateOnly s_november = new(2026, 11, 1);

    private static ChargeContract Contract(DateOnly start) =>
        new(Guid.NewGuid(), Guid.NewGuid(), start, null, [new(start, null)]);

    private static ChargePolicy Prepaid(CalculationMethod method, long fixedAmount)
    {
        var (service, series) = ServiceDefinition.Create(
            s_property,
            "NET",
            "Internet",
            ServiceCategory.Other,
            "Giá",
            ChargeTiming.Prepaid
        );
        var version = ServicePolicyVersion.Create(
            series,
            ServiceCategory.Other,
            new DateOnly(2026, 11, 1),
            method,
            null,
            fixedAmount,
            null
        );
        version.Publish();
        return new ChargePolicy(service.Id, ServiceCategory.Other, series.Id, version, false);
    }

    [Test]
    public void Rent_for_a_mid_month_move_in_is_prorated_by_days()
    {
        var rent = PrepaidCalculator.Rent(
            s_november,
            Contract(new DateOnly(2026, 11, 16)),
            3_000_000
        );

        rent.ShouldNotBeNull();
        rent.Amount.ShouldBe(1_500_000);
        rent.Breakdown.ChargeableDays.ShouldBe(15);
        rent.Breakdown.DaysInMonth.ShouldBe(30);
    }

    [Test]
    public void Rent_for_a_full_month_is_the_monthly_rent()
    {
        PrepaidCalculator
            .Rent(s_november, Contract(new DateOnly(2026, 10, 1)), 3_000_000)!
            .Amount.ShouldBe(3_000_000);
    }

    [Test]
    public void Rent_is_null_before_the_charge_start()
    {
        PrepaidCalculator
            .Rent(s_november, Contract(new DateOnly(2026, 12, 1)), 3_000_000)
            .ShouldBeNull();
    }

    [Test]
    public void Fixed_room_fee_is_prorated_like_the_rent()
    {
        var fees = PrepaidCalculator.Fees(
            s_november,
            Contract(new DateOnly(2026, 11, 16)),
            [Prepaid(CalculationMethod.FixedPerRoom, 100_000)],
            1
        );

        fees.MissingPrice.ShouldBeEmpty();
        fees.Charges.Single().Amount.ShouldBe(50_000);
    }

    [Test]
    public void Per_person_fee_counts_current_occupants_for_every_chargeable_day()
    {
        var fees = PrepaidCalculator.Fees(
            s_november,
            Contract(new DateOnly(2026, 11, 16)),
            [Prepaid(CalculationMethod.FixedPerPerson, 60_000)],
            2
        );

        var fee = fees.Charges.Single();
        fee.Quantity.ShouldBe(2 * 15);
        fee.Amount.ShouldBe(60_000);
        fee.Breakdown.OccupantDays.ShouldBe(30);
    }

    [Test]
    public void Per_person_fee_is_skipped_without_occupants()
    {
        PrepaidCalculator
            .Fees(
                s_november,
                Contract(new DateOnly(2026, 11, 1)),
                [Prepaid(CalculationMethod.FixedPerPerson, 60_000)],
                0
            )
            .Charges.ShouldBeEmpty();
    }

    [Test]
    public void Service_without_a_price_is_reported_missing()
    {
        var (service, series) = ServiceDefinition.Create(
            s_property,
            "TV",
            "TV",
            ServiceCategory.Other,
            "Giá",
            ChargeTiming.Prepaid
        );
        var fees = PrepaidCalculator.Fees(
            s_november,
            Contract(new DateOnly(2026, 11, 1)),
            [new ChargePolicy(service.Id, ServiceCategory.Other, series.Id, null, false)],
            1
        );

        fees.MissingPrice.ShouldBe([service.Id]);
        fees.Charges.ShouldBeEmpty();
    }
}
