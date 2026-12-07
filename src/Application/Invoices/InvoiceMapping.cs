using System.Text.Json;
using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Application.Invoices;

internal static class InvoiceMapping
{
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

    internal static InvoiceDto ToDto(
        this Invoice invoice,
        IReadOnlyList<InvoiceWarningDto> warnings
    ) =>
        new(
            invoice.Id,
            invoice.ContractId,
            invoice.ContractCode,
            invoice.RoomId,
            invoice.RoomCode,
            InvoiceValues.MonthCode(invoice.Month),
            invoice.Code,
            invoice.Status.ToCanonicalValue(),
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
            invoice.OriginalTotal ?? invoice.Total,
            invoice.PriorOutstanding ?? 0,
            invoice.CancelReason,
            [.. invoice.Lines.OrderBy(line => line.SortOrder).Select(line => line.ToDto())],
            warnings,
            invoice.Created,
            invoice.LastModified,
            invoice.Version
        );

    /// <summary>Generated lines carry their days as JSON; a charge breakdown has other fields.</summary>
    private static InvoiceLineBreakdown? TryBreakdown(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<InvoiceLineBreakdown>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
