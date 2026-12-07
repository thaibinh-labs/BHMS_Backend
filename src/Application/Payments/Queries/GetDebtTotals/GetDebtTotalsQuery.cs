using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Queries.GetDebtTotals;

[Authorize(Capabilities.InvoiceRead, AuthorizationScope.Property)]
public sealed record GetDebtTotalsQuery(
    Guid PropertyId,
    Guid? ContractId = null,
    string? RoomCode = null,
    bool? OverdueOnly = null,
    string? Recipient = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    long? MinOutstanding = null,
    long? MaxOutstanding = null
) : IRequest<Result<DebtTotalsDto>>, IPropertyRequest, IDebtFilter;
