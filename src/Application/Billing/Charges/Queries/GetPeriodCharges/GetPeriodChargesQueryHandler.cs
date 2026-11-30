using BHMS_Backend.Application.Billing.Periods;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Charges.Queries.GetPeriodCharges;

public sealed class GetPeriodChargesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetPeriodChargesQuery, Result<PeriodChargesDto>>
{
    public async Task<Result<PeriodChargesDto>> Handle(
        GetPeriodChargesQuery request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context
            .BillingPeriods.AsNoTracking()
            .FindInPropertyAsync(request.PropertyId, request.BillingPeriodId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result<PeriodChargesDto>.Failure(loaded.Error);
        }
        var period = loaded.Value;
        var inputs = await ChargeInputs.LoadAsync(context, period, cancellationToken);
        var codes = await context
            .Services.AsNoTracking()
            .Where(service => service.PropertyId == period.PropertyId)
            .ToDictionaryAsync(
                service => service.Id,
                service => service.Code.Value,
                cancellationToken
            );
        var roomIds = inputs
            .Subjects.Select(subject => subject.Contract.RoomId)
            .Distinct()
            .ToArray();
        var rooms = await context
            .Rooms.AsNoTracking()
            .Where(room => roomIds.Contains(room.Id))
            .ToDictionaryAsync(room => room.Id, room => room.Code.Value, cancellationToken);

        var done = await ChargeFinalizer.FinalizedContractsAsync(
            context,
            period.Id,
            cancellationToken
        );
        var stored = await context
            .FinalizedCharges.AsNoTracking()
            .Where(charge => charge.BillingPeriodId == period.Id)
            .ToListAsync(cancellationToken);
        var contracts = inputs
            .Subjects.Select(subject =>
            {
                if (done.Contains(subject.Contract.ContractId))
                {
                    var final = stored
                        .Where(charge => charge.ContractId == subject.Contract.ContractId)
                        .Select(charge => charge.ToDto(codes[charge.ServiceId]))
                        .ToList();
                    return new ContractChargesDto(
                        subject.Contract.ContractId,
                        subject.ContractCode,
                        subject.Contract.RoomId,
                        rooms[subject.Contract.RoomId],
                        subject.Contract.ActualEndDate,
                        true,
                        final.Sum(charge => charge.Amount),
                        final,
                        [],
                        subject.UsageRecords
                    );
                }
                var result = inputs.Calculate(subject);
                var charges = result
                    .Lines.Select(line => line.ToDto(codes[line.ServiceId]))
                    .ToList();
                return new ContractChargesDto(
                    subject.Contract.ContractId,
                    subject.ContractCode,
                    subject.Contract.RoomId,
                    rooms[subject.Contract.RoomId],
                    subject.Contract.ActualEndDate,
                    false,
                    charges.Sum(charge => charge.Amount),
                    charges,
                    result
                        .Blockers.Select(blocker => new ChargeBlockerDto(
                            blocker.ServiceId,
                            codes[blocker.ServiceId],
                            blocker.Code
                        ))
                        .ToList(),
                    subject.UsageRecords
                );
            })
            .ToList();
        return Result<PeriodChargesDto>.Success(
            new PeriodChargesDto(
                period.Id,
                period.Code,
                period.Status.ToCanonicalValue(),
                contracts.Sum(contract => contract.Blockers.Count),
                contracts.Sum(contract => contract.Total),
                contracts
            )
        );
    }
}
