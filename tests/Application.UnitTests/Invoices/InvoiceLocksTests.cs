using BHMS_Backend.Application.Invoices;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Invoices;

public sealed class InvoiceLocksTests
{
    private static readonly DateOnly s_month = new(2026, 11, 1);

    [Test]
    public void Later_keeps_the_latest_of_two_optional_months()
    {
        var earlier = new DateOnly(2026, 10, 1);

        InvoiceLocks.Later(earlier, s_month).ShouldBe(s_month);
        InvoiceLocks.Later(s_month, earlier).ShouldBe(s_month);
        InvoiceLocks.Later(null, earlier).ShouldBe(earlier);
        InvoiceLocks.Later(null, null).ShouldBeNull();
    }
}
