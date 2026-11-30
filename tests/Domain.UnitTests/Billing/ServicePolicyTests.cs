using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Billing;

public sealed class ServicePolicyTests
{
    private static readonly DateOnly s_december = new(2026, 12, 1);

    private static (ServiceDefinition Service, ServicePolicySeries Series) Service(
        ServiceCategory category = ServiceCategory.Electricity,
        ChargeTiming timing = ChargeTiming.Arrears
    ) =>
        ServiceDefinition.Create(
            Guid.NewGuid(),
            " dien ",
            " Điện ",
            category,
            " Giá chung ",
            timing
        );

    [Test]
    public void CreatingAServiceShouldCreateItsDefaultSeries()
    {
        var (service, series) = Service();

        service.Code.Value.ShouldBe("dien");
        service.Name.ShouldBe("Điện");
        series.ServiceId.ShouldBe(service.Id);
        series.PropertyId.ShouldBe(service.PropertyId);
        series.Name.ShouldBe("Giá chung");
        series.IsDefault.ShouldBeTrue();
        series.Timing.ShouldBe(ChargeTiming.Arrears);
    }

    [TestCase(ServiceCategory.Electricity, CalculationMethod.MeteredRoom, true)]
    [TestCase(ServiceCategory.Water, CalculationMethod.FixedPerPerson, true)]
    [TestCase(ServiceCategory.Electricity, CalculationMethod.Quantity, false)]
    [TestCase(ServiceCategory.Other, CalculationMethod.MeteredRoom, false)]
    [TestCase(ServiceCategory.Other, CalculationMethod.Quantity, true)]
    [TestCase(ServiceCategory.Other, CalculationMethod.NotApplicable, true)]
    public void AMethodShouldFitTheServiceCategory(
        ServiceCategory category,
        CalculationMethod method,
        bool fits
    ) => ServicePolicyVersion.Fits(category, ChargeTiming.Arrears, method).ShouldBe(fits);

    [TestCase(CalculationMethod.FixedPerRoom, true)]
    [TestCase(CalculationMethod.Included, true)]
    [TestCase(CalculationMethod.MeteredRoom, false)]
    [TestCase(CalculationMethod.Quantity, false)]
    public void APrepaidSeriesShouldTakeOnlyFixedAmounts(CalculationMethod method, bool fits) =>
        ServicePolicyVersion
            .Fits(ServiceCategory.Other, ChargeTiming.Prepaid, method)
            .ShouldBe(fits || method == CalculationMethod.NotApplicable);

    [Test]
    public void APriceShouldMatchTheMethod()
    {
        ServicePolicyVersion.IsValidPrice(CalculationMethod.MeteredRoom, 3500, null).ShouldBeTrue();
        ServicePolicyVersion
            .IsValidPrice(CalculationMethod.MeteredRoom, null, null)
            .ShouldBeFalse();
        ServicePolicyVersion.IsValidPrice(CalculationMethod.MeteredRoom, -1, null).ShouldBeFalse();
        ServicePolicyVersion
            .IsValidPrice(CalculationMethod.FixedPerRoom, null, 100_000)
            .ShouldBeTrue();
        ServicePolicyVersion
            .IsValidPrice(CalculationMethod.FixedPerRoom, 1, 100_000)
            .ShouldBeFalse();
        ServicePolicyVersion.IsValidPrice(CalculationMethod.Included, null, null).ShouldBeTrue();
        ServicePolicyVersion.IsValidPrice(CalculationMethod.NotApplicable, 0, null).ShouldBeFalse();
    }

    [Test]
    public void AVersionShouldMoveFromDraftToActiveToCancelled()
    {
        var (service, series) = Service();
        var version = ServicePolicyVersion.Create(
            series,
            service.Category,
            s_december,
            CalculationMethod.MeteredRoom,
            3500,
            null,
            null
        );

        version.Status.ShouldBe(PolicyVersionStatus.Draft);
        version.Cancel().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        version.Publish().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        version.Publish().ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        version.Update(
            series,
            service.Category,
            s_december,
            CalculationMethod.MeteredRoom,
            3800,
            null,
            "Giá mới"
        );
        version.UnitPrice.ShouldBe(3800);
        version.Cancel().ShouldBe(LifecycleTransitionOutcome.Succeeded);
        Should.Throw<InvalidOperationException>(() =>
            version.Update(
                series,
                service.Category,
                s_december,
                CalculationMethod.Included,
                null,
                null,
                null
            )
        );
    }

    [Test]
    public void AVersionShouldRefuseAMethodOrMonthThatDoesNotFit()
    {
        var (service, series) = Service();

        Should.Throw<ArgumentException>(() =>
            ServicePolicyVersion.Create(
                series,
                service.Category,
                s_december,
                CalculationMethod.Quantity,
                1,
                null,
                null
            )
        );
        Should.Throw<ArgumentException>(() =>
            ServicePolicyVersion.Create(
                series,
                service.Category,
                s_december.AddDays(1),
                CalculationMethod.MeteredRoom,
                1,
                null,
                null
            )
        );
    }

    [Test]
    public void AMonthShouldBeReadAsItsFirstDay()
    {
        ServicePolicyVersion.TryParseMonth("2026-12", out var month).ShouldBeTrue();
        month.ShouldBe(s_december);
        ServicePolicyVersion.MonthCode(month).ShouldBe("2026-12");
        ServicePolicyVersion.TryParseMonth("2026-13", out _).ShouldBeFalse();
        ServicePolicyVersion.TryParseMonth("2026/12", out _).ShouldBeFalse();
        ServicePolicyVersion.TryParseMonth(null, out _).ShouldBeFalse();
    }

    [Test]
    public void TheDefaultShouldMoveBetweenSeries()
    {
        var (service, first) = Service();
        var second = ServicePolicySeries.Create(service, "Giá ưu đãi", ChargeTiming.Arrears);

        second.IsDefault.ShouldBeFalse();
        first.ClearDefault();
        second.MakeDefault();
        first.IsDefault.ShouldBeFalse();
        second.IsDefault.ShouldBeTrue();
    }
}
