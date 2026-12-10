using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Reports;

public sealed class ReportScopeTests
{
    private static readonly Guid s_a = Guid.NewGuid();
    private static readonly Guid s_b = Guid.NewGuid();
    private static readonly Guid s_c = Guid.NewGuid();

    private static PropertyScope Scoped(params Guid[] ids) => new(false, ids.ToHashSet());

    [Test]
    public void An_empty_selection_reads_the_whole_scope()
    {
        var scope = ReportScope.Resolve([], Scoped(s_a, s_b));

        scope.IsGlobal.ShouldBeFalse();
        scope.PropertyIds.ShouldBe([s_a, s_b], ignoreOrder: true);
    }

    [Test]
    public void No_selection_reads_the_whole_scope()
    {
        ReportScope.Resolve(null, Scoped(s_a)).PropertyIds.ShouldBe([s_a]);
    }

    [Test]
    public void A_selection_is_cut_down_to_the_scope()
    {
        var scope = ReportScope.Resolve([s_a, s_c], Scoped(s_a, s_b));

        scope.PropertyIds.ShouldBe([s_a]);
    }

    [Test]
    public void A_selection_outside_the_scope_leaves_nothing_to_read()
    {
        var scope = ReportScope.Resolve([s_c], Scoped(s_a, s_b));

        scope.IsEmpty.ShouldBeTrue();
        scope.PropertyIds.ShouldBeEmpty();
    }

    [Test]
    public void A_scope_without_any_Property_is_empty()
    {
        ReportScope.Resolve(null, Scoped()).IsEmpty.ShouldBeTrue();
    }

    [Test]
    public void Global_access_without_a_selection_lists_no_ids_and_filters_nothing()
    {
        var scope = ReportScope.Resolve([], new PropertyScope(true, new HashSet<Guid>()));
        var rows = new[] { new Row(s_a), new Row(s_c) }.AsQueryable();

        scope.IsGlobal.ShouldBeTrue();
        scope.IsEmpty.ShouldBeFalse();
        scope.PropertyIds.ShouldBeEmpty();
        scope.Apply(rows, row => row.PropertyId).Count().ShouldBe(2);
    }

    [Test]
    public void Global_access_with_a_selection_reads_only_the_selection()
    {
        var scope = ReportScope.Resolve([s_a, s_a], new PropertyScope(true, new HashSet<Guid>()));

        scope.IsGlobal.ShouldBeFalse();
        scope.PropertyIds.ShouldBe([s_a]);
    }

    [Test]
    public void Apply_keeps_only_rows_of_the_Properties_in_scope()
    {
        var rows = new[] { new Row(s_a), new Row(s_b), new Row(s_c) }.AsQueryable();

        var kept = ReportScope
            .Resolve([s_a, s_c], Scoped(s_a, s_b))
            .Apply(rows, row => row.PropertyId)
            .ToList();

        kept.Select(row => row.PropertyId).ShouldBe([s_a]);
    }

    private sealed record Row(Guid PropertyId);
}
