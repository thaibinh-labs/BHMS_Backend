namespace BHMS_Backend.Domain.Invoices;

/// <summary>Where an issued invoice stands, derived from its total and what is allocated to it.</summary>
public enum SettlementStatus
{
    Unpaid,
    PartiallyPaid,
    Paid,
}

public static class InvoiceSettlement
{
    public static IReadOnlyList<string> Statuses { get; } = ["unpaid", "partially_paid", "paid"];

    public static string ToCanonicalValue(this SettlementStatus value) => Statuses[(int)value];

    public static long Outstanding(long total, long allocated) => Math.Max(0, total - allocated);

    public static SettlementStatus StatusOf(long total, long allocated) =>
        allocated <= 0 ? SettlementStatus.Unpaid
        : allocated >= total ? SettlementStatus.Paid
        : SettlementStatus.PartiallyPaid;

    /// <summary>Overdue is derived, never stored: owed money after the due date.</summary>
    public static bool IsOverdue(long outstanding, DateOnly dueDate, DateOnly today) =>
        outstanding > 0 && today > dueDate;
}
