using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Application.Reports.Operational;
using BHMS_Backend.Application.Reports.Operational.Queries.GetOperationalSummary;
using BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalContracts;
using BHMS_Backend.Domain.Constants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Reports;

public sealed class OperationalReportTests
{
    [Test]
    public void Counts_split_rooms_by_status_and_exclude_inactive_from_the_rate()
    {
        var figures = new OperationalCounts(5, 2, 1, 1, 1, 1, 0, 2).ToFigures();

        figures.TotalRooms.ShouldBe(5);
        figures.RentableRooms.ShouldBe(4);
        figures.OccupancyRate.ShouldBe(25);
        figures.InactiveRooms.ShouldBe(1);
        figures.ActiveContracts.ShouldBe(1);
        figures.CurrentOccupants.ShouldBe(2);
    }

    [Test]
    public void Counts_without_rentable_rooms_have_a_zero_rate()
    {
        OperationalCounts.Empty.ToFigures().OccupancyRate.ShouldBe(0);
        new OperationalCounts(2, 0, 0, 0, 2, 0, 0, 0).ToFigures().OccupancyRate.ShouldBe(0);
    }

    [Test]
    public void The_total_rate_comes_from_the_summed_counts_not_the_average_of_rates()
    {
        var first = new OperationalCounts(1, 0, 1, 0, 0, 0, 0, 0);
        var second = new OperationalCounts(3, 3, 0, 0, 0, 0, 0, 0);

        var total = OperationalCounts.Sum([first, second]).ToFigures();

        first.ToFigures().OccupancyRate.ShouldBe(100);
        second.ToFigures().OccupancyRate.ShouldBe(0);
        total.OccupancyRate.ShouldBe(25);
        total.TotalRooms.ShouldBe(4);
    }

    [Test]
    public void The_ending_soon_window_runs_from_today_to_thirty_days_ahead()
    {
        var today = new DateOnly(2026, 12, 10);

        OperationalRules.LastEndingSoonDate(today).ShouldBe(new DateOnly(2027, 1, 9));
    }

    [Test]
    public void A_selection_may_hold_at_most_fifty_distinct_Properties()
    {
        var validator = new GetOperationalSummaryQueryValidator();
        var fifty = Enumerable.Range(0, 50).Select(_ => Guid.NewGuid()).ToList();

        validator.Validate(new GetOperationalSummaryQuery(fifty)).IsValid.ShouldBeTrue();
        validator
            .Validate(new GetOperationalSummaryQuery([.. fifty, Guid.NewGuid()]))
            .IsValid.ShouldBeFalse();
        validator.Validate(new GetOperationalSummaryQuery([Guid.Empty])).IsValid.ShouldBeFalse();
        validator.Validate(new GetOperationalSummaryQuery()).IsValid.ShouldBeTrue();
    }

    [Test]
    public void A_contract_search_rejects_an_inverted_start_range_and_a_big_page()
    {
        var validator = new SearchOperationalContractsQueryValidator();

        validator
            .Validate(
                new SearchOperationalContractsQuery(
                    null,
                    new DateOnly(2026, 5, 2),
                    new DateOnly(2026, 5, 1)
                )
            )
            .Errors.Select(error => error.PropertyName)
            .ShouldBe(["StartTo"]);
        validator
            .Validate(new SearchOperationalContractsQuery { PageSize = 101 })
            .Errors.Select(error => error.PropertyName)
            .ShouldBe(["PageSize"]);
    }

    [Test]
    public void Visibility_follows_the_capability_at_each_Property()
    {
        var managed = Guid.NewGuid();
        var cashiered = Guid.NewGuid();
        var access = new PropertyScope(false, new HashSet<Guid> { managed, cashiered })
        {
            Roles = new Dictionary<Guid, string>
            {
                [managed] = Roles.Manager,
                [cashiered] = Roles.CashierAccountant,
            },
        };

        var canManage = ReportVisibility.Holds(access, Capabilities.ContractManage);

        canManage(managed).ShouldBeTrue();
        canManage(cashiered).ShouldBeFalse();
        canManage(Guid.NewGuid()).ShouldBeFalse();
        ReportVisibility
            .Holds(new PropertyScope(true, new HashSet<Guid>()), Capabilities.ContractManage)(
                Guid.NewGuid()
            )
            .ShouldBeTrue();
    }
}
