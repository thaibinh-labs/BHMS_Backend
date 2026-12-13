using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Payments.Queries;
using BHMS_Backend.Application.Reports.Common;

namespace BHMS_Backend.Application.Reports.Financial.Queries.SearchFinancialDebt;

/// <summary>
/// The issued Invoices that still owe money across the selected Properties, oldest due date first.
/// <c>Bucket</c> keeps one overdue bucket of the Debt breakdown and <c>RoomId</c> one Room of its
/// top list; the other filters are the ones of the single-Property Debt list.
/// </summary>
[Authorize(Capabilities.ReportFinancialRead, AuthorizationScope.PropertyCollection)]
public sealed record SearchFinancialDebtQuery(
    Guid? ContractId = null,
    Guid? RoomId = null,
    string? RoomCode = null,
    bool? OverdueOnly = null,
    string? Bucket = null,
    string? Recipient = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    long? MinOutstanding = null,
    long? MaxOutstanding = null,
    DateTimeOffset? GeneratedAt = null
) : ReportPagedQuery<FinancialDebtRowDto>, IDebtCriteria;
