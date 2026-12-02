using BHMS_Backend.Application.Billing.Assignments;
using BHMS_Backend.Domain.Billing;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Billing;

public sealed class PolicyResolverTests
{
    private static readonly Guid s_property = Guid.NewGuid();
    private static readonly Guid s_contract = Guid.NewGuid();

    private static DateOnly Month(int year, int month) => new(year, month, 1);

    private static ServicePolicyVersion Active(
        ServiceDefinition service,
        ServicePolicySeries series,
        DateOnly start,
        long price
    )
    {
        var version = ServicePolicyVersion.Create(
            series,
            service.Category,
            start,
            CalculationMethod.MeteredRoom,
            price,
            null,
            null
        );
        version.Publish();
        return version;
    }

    private static ContractServiceAssignment Assign(
        ServiceDefinition service,
        AssignmentChoice choice,
        DateOnly start,
        ServicePolicySeries? series = null
    )
    {
        var assignment = ContractServiceAssignment.Create(
            s_property,
            s_contract,
            series,
            service.Id,
            start,
            choice,
            "Thỏa thuận riêng"
        );
        assignment.Created = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return assignment;
    }

    [Test]
    public void AContractShouldFollowTheDefaultSeriesUntilAnAssignmentStarts()
    {
        var (service, standard) = ServiceDefinition.Create(
            s_property,
            "DIEN",
            "Điện",
            ServiceCategory.Electricity,
            "Giá chung",
            ChargeTiming.Arrears
        );
        var discount = ServicePolicySeries.Create(service, "Giá ưu đãi", ChargeTiming.Arrears);
        var versions = new[]
        {
            Active(service, standard, Month(2026, 12), 3500),
            Active(service, standard, Month(2027, 3), 3800),
            Active(service, discount, Month(2026, 12), 3000),
        };
        var assignments = new[]
        {
            Assign(service, AssignmentChoice.Series, Month(2027, 1), discount),
            Assign(service, AssignmentChoice.NotApplicable, Month(2027, 4)),
            Assign(service, AssignmentChoice.Default, Month(2027, 6)),
        };

        ServiceAt(Month(2026, 11)).Version.ShouldBeNull();
        var december = ServiceAt(Month(2026, 12));
        december.Source.ShouldBe(PolicyResolver.SourceDefault);
        december.SeriesId.ShouldBe(standard.Id);
        december.Version!.UnitPrice.ShouldBe(3500);
        var february = ServiceAt(Month(2027, 2));
        february.Source.ShouldBe(PolicyResolver.SourceAssignment);
        february.SeriesId.ShouldBe(discount.Id);
        february.Version!.UnitPrice.ShouldBe(3000);
        var april = ServiceAt(Month(2027, 4));
        april.Applies.ShouldBeFalse();
        april.Source.ShouldBe(PolicyResolver.SourceAssignment);
        april.SeriesId.ShouldBeNull();
        var june = ServiceAt(Month(2027, 6));
        june.Source.ShouldBe(PolicyResolver.SourceDefault);
        june.SeriesId.ShouldBe(standard.Id);
        june.Version!.UnitPrice.ShouldBe(3800);

        ResolvedServiceDto ServiceAt(DateOnly month) =>
            PolicyResolver.Resolve(service, [standard, discount], versions, assignments, month);
    }

    [Test]
    public void ACancelledOrDraftVersionShouldNotApply()
    {
        var (service, series) = ServiceDefinition.Create(
            s_property,
            "NUOC",
            "Nước",
            ServiceCategory.Water,
            "Giá chung",
            ChargeTiming.Arrears
        );
        var used = Active(service, series, Month(2026, 12), 15_000);
        var cancelled = Active(service, series, Month(2027, 1), 20_000);
        cancelled.Cancel();
        var draft = ServicePolicyVersion.Create(
            series,
            service.Category,
            Month(2027, 1),
            CalculationMethod.MeteredRoom,
            25_000,
            null,
            null
        );

        var resolved = PolicyResolver.Resolve(
            service,
            [series],
            [used, cancelled, draft],
            [],
            Month(2027, 2)
        );

        resolved.Version!.Id.ShouldBe(used.Id);
        resolved.Applies.ShouldBeTrue();
    }
}
