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

    [Test]
    public void Adjust_changes_the_effective_total_but_not_below_what_is_allocated()
    {
        var invoice = Draft();
        invoice.Issue("P1", 1, s_today, 0, null, s_now);

        invoice.CanAdjustBy(-500_000, 2_000_000).ShouldBeTrue();
        invoice.CanAdjustBy(-1_100_000, 2_000_000).ShouldBeFalse();
        var adjustment = invoice.Adjust(-500_000, "Discount", "Goodwill", 2_000_000, null, s_now);

        adjustment.Amount.ShouldBe(-500_000);
        invoice.OriginalTotal.ShouldBe(3_000_000);
        invoice.AdjustedTotal.ShouldBe(2_500_000);
        invoice.CurrentTotal.ShouldBe(2_500_000);
        Should.Throw<InvalidOperationException>(() =>
            invoice.Adjust(-600_000, "More", "Goodwill", 2_000_000, null, s_now)
        );
    }

    [Test]
    public void Current_total_follows_the_lines_of_a_draft()
    {
        var invoice = Draft();

        invoice.AdjustedTotal.ShouldBe(0);
        invoice.CurrentTotal.ShouldBe(3_000_000);
    }

    [Test]
    public void Adjust_refuses_a_draft()
    {
        Should.Throw<InvalidOperationException>(() =>
            Draft().Adjust(100, "Fee", "Late", 0, null, s_now)
        );
    }

    [Test]
    public void Cancel_issued_frees_the_sources_unless_the_invoice_was_adjusted()
    {
        var plain = Draft();
        plain.Issue("P1", 1, s_today, 0, null, s_now);
        plain
            .CancelIssued("Wrong room", null, s_now)
            .ShouldBe(LifecycleTransitionOutcome.Succeeded);
        plain.Status.ShouldBe(InvoiceStatus.Cancelled);
        plain.Lines.ShouldAllBe(line => !line.IsSourceActive);

        var adjusted = Draft();
        adjusted.Issue("P1", 2, s_today, 0, null, s_now);
        adjusted.Adjust(100, "Fee", "Late", 0, null, s_now);
        adjusted
            .CancelIssued("Wrong room", null, s_now)
            .ShouldBe(LifecycleTransitionOutcome.InvalidCurrentState);
    }

    [Test]
    public void Settlement_draft_is_flagged_and_a_move_out_reduction_is_marked()
    {
        var invoice = Invoice.DraftSettlement(
            Guid.NewGuid(),
            s_contract,
            Guid.NewGuid(),
            s_month,
            new("HD-1", "101", Guid.NewGuid(), "An", null, null, null),
            s_today,
            [],
            s_now
        );
        invoice.IsSettlement.ShouldBeTrue();

        var issued = Draft();
        issued.IsSettlement.ShouldBeFalse();
        issued.Issue("P1", 3, s_today, 0, null, s_now);
        var reduction = issued.ReduceForMoveOut(-100, "Move-out reduction", "Days", 0, null, s_now);
        reduction.IsMoveOutReduction.ShouldBeTrue();
        issued
            .Adjust(-100, "Discount", "Goodwill", 0, null, s_now)
            .IsMoveOutReduction.ShouldBeFalse();
    }
}
