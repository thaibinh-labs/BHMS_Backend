using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Invoices;

public sealed class InvoiceTests
{
    private static readonly DateOnly s_month = new(2026, 11, 1);
    private static readonly DateTimeOffset s_now = new(2026, 11, 20, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly s_today = new(2026, 11, 20);
    private static readonly Guid s_contract = Guid.NewGuid();

    private static Invoice Draft(long rent = 3_000_000, DateOnly? due = null) =>
        Invoice.Draft(
            Guid.NewGuid(),
            s_contract,
            Guid.NewGuid(),
            s_month,
            new("C-1", "R-101", Guid.NewGuid(), "An", null, null, 5),
            due ?? s_today,
            [InvoiceLine.Rent(s_contract, s_month, rent, rent, "{}")],
            s_now
        );

    private static InvoiceLine Discount(long amount) =>
        InvoiceLine.Manual(
            InvoiceLineKind.ManualDiscount,
            s_month,
            "Giảm giá",
            amount,
            "Khách quen"
        );

    [Test]
    public void Issue_fixes_code_date_and_total()
    {
        var invoice = Draft();

        invoice
            .Issue("P1", 7, s_today, 500_000, null, s_now)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);

        invoice.Status.ShouldBe(InvoiceStatus.Issued);
        invoice.Code.ShouldBe("INV-P1-0007");
        invoice.OriginalTotal.ShouldBe(3_000_000);
        invoice.PriorOutstanding.ShouldBe(500_000);
        invoice.IssueDate.ShouldBe(s_today);
    }

    [Test]
    public void Issued_invoice_cannot_be_saved_or_cancelled()
    {
        var invoice = Draft();
        invoice.Issue("P1", 1, s_today, 0, null, s_now);

        invoice
            .Save(s_today, null, [], s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
        invoice
            .CancelDraft("Nhầm", null, s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [Test]
    public void Issue_rejects_a_due_date_before_today()
    {
        Should.Throw<InvalidOperationException>(() =>
            Draft(due: s_today.AddDays(-1)).Issue("P1", 1, s_today, 0, null, s_now)
        );
    }

    [Test]
    public void Save_replaces_manual_lines_and_keeps_generated_ones()
    {
        var invoice = Draft();

        invoice.Save(s_today, "ghi chú", [Discount(200_000)], s_now);
        invoice.Save(s_today, null, [Discount(300_000)], s_now);

        invoice.Lines.Count.ShouldBe(2);
        invoice.Total.ShouldBe(2_700_000);
    }

    [Test]
    public void Save_rejects_a_negative_total()
    {
        Should.Throw<ArgumentException>(() =>
            Draft().Save(s_today, null, [Discount(3_500_000)], s_now)
        );
    }

    [Test]
    public void Cancel_frees_the_sources()
    {
        var invoice = Draft();

        invoice
            .CancelDraft("Nhầm tháng", null, s_now)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);

        invoice.Status.ShouldBe(InvoiceStatus.Cancelled);
        invoice.Lines.ShouldAllBe(line => !line.IsSourceActive);
    }

    [Test]
    public void Billing_day_rolls_to_the_next_month_when_passed()
    {
        InvoiceValues
            .NextBillingDay(new DateOnly(2026, 11, 20), 5)
            .ShouldBe(new DateOnly(2026, 12, 5));
        InvoiceValues
            .NextBillingDay(new DateOnly(2026, 11, 3), 5)
            .ShouldBe(new DateOnly(2026, 11, 5));
        InvoiceValues
            .NextBillingDay(new DateOnly(2027, 2, 10), 31)
            .ShouldBe(new DateOnly(2027, 2, 28));
    }
}
