using System.Text.Json;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices;

internal static class InvoiceMapping
{
    // A line's breakdown is written in two casings: PascalCase for rent and prepaid lines, and
    // camelCase for the finalized charge an arrears line copies. Reading ignores case.
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    internal static InvoiceLineDto ToDto(this InvoiceLine line)
    {
        var breakdown = string.IsNullOrEmpty(line.Breakdown) ? null : TryBreakdown(line.Breakdown);
        return new(
            line.Id,
            line.Kind.ToCanonicalValue(),
            InvoiceValues.MonthCode(line.Month),
            line.ServiceId,
            line.Label,
            line.Method,
            line.Description,
            line.Reason,
            line.Quantity,
            line.UnitAmount,
            line.Amount,
            breakdown?.ChargeableDays,
            breakdown?.DaysInMonth,
            breakdown?.OccupantDays,
            line.FinalizedChargeId
        );
    }

    /// <summary>Paid, outstanding, settlement and overdue are derived for an issued invoice only.</summary>
    internal static (long Paid, long Outstanding, string? Status, bool Overdue) Settle(
        InvoiceStatus status,
        long total,
        long paid,
        DateOnly dueDate,
        DateOnly today
    )
    {
        if (status != InvoiceStatus.Issued)
        {
            return (0, 0, null, false);
        }
        var outstanding = InvoiceSettlement.Outstanding(total, paid);
        return (
            paid,
            outstanding,
            InvoiceSettlement.StatusOf(total, paid).ToCanonicalValue(),
            InvoiceSettlement.IsOverdue(outstanding, dueDate, today)
        );
    }

    internal static InvoiceDto ToDto(
        this Invoice invoice,
        IReadOnlyList<InvoiceWarningDto> warnings,
        IReadOnlyList<InvoiceAdjustmentDto> adjustments,
        IReadOnlyList<InvoiceAllocationDto> allocations,
        long paid,
        DateOnly today
    )
    {
        var total = invoice.OriginalTotal is null ? invoice.Total : invoice.AdjustedTotal;
        var settled = Settle(invoice.Status, total, paid, invoice.DueDate, today);
        return new(
            invoice.Id,
            invoice.ContractId,
            invoice.ContractCode,
            invoice.RoomId,
            invoice.RoomCode,
            InvoiceValues.MonthCode(invoice.Month),
            invoice.Code,
            invoice.Status.ToCanonicalValue(),
            invoice.IsSettlement,
            invoice.IssueDate,
            invoice.DueDate,
            invoice.Note,
            new(
                invoice.RecipientTenantId,
                invoice.RecipientName,
                invoice.RecipientPhone,
                invoice.RecipientEmail
            ),
            invoice.BillingDay,
            total,
            settled.Paid,
            settled.Outstanding,
            settled.Status,
            settled.Overdue,
            invoice.PriorOutstanding ?? 0,
            invoice.CancelReason,
            [.. invoice.Lines.OrderBy(line => line.SortOrder).Select(line => line.ToDto())],
            adjustments,
            allocations,
            warnings,
            invoice.Created,
            invoice.LastModified,
            invoice.Version
        );
    }

    /// <summary>Generated lines carry their days as JSON; a charge breakdown has other fields.</summary>
    private static InvoiceLineBreakdown? TryBreakdown(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<InvoiceLineBreakdown>(json, s_json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
