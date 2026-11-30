using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Charges.Queries.ListFinalizedCharges;

public sealed class ListFinalizedChargesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<ListFinalizedChargesQuery, Result<IReadOnlyList<FinalizedChargeDto>>>
{
    public async Task<Result<IReadOnlyList<FinalizedChargeDto>>> Handle(
        ListFinalizedChargesQuery request,
        CancellationToken cancellationToken
    )
    {
        // Scope first: only this Property's charges are read.
        var charges = context
            .FinalizedCharges.AsNoTracking()
            .Where(charge => charge.PropertyId == request.PropertyId);
        if (request.ContractId is { } contractId)
        {
            charges = charges.Where(charge => charge.ContractId == contractId);
        }
        if (request.BillingPeriodId is { } periodId)
        {
            charges = charges.Where(charge => charge.BillingPeriodId == periodId);
        }
        var rows = await charges
            .OrderBy(charge => charge.PeriodMonth)
            .ThenBy(charge => charge.ContractId)
            .ThenBy(charge => charge.ServiceId)
            .ToListAsync(cancellationToken);
        var codes = await context
            .Services.AsNoTracking()
            .Where(service => service.PropertyId == request.PropertyId)
            .ToDictionaryAsync(
                service => service.Id,
                service => service.Code.Value,
                cancellationToken
            );
        return Result<IReadOnlyList<FinalizedChargeDto>>.Success(
            rows.Select(charge => new FinalizedChargeDto(
                    charge.Id,
                    charge.BillingPeriodId,
                    ServicePolicyVersion.MonthCode(charge.PeriodMonth),
                    charge.ContractId,
                    charge.ToDto(codes[charge.ServiceId]),
                    charge.Created
                ))
                .ToList()
        );
    }
}
