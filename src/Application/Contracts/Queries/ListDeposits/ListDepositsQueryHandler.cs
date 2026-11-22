using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Queries.ListDeposits;

public sealed class ListDepositsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<ListDepositsQuery, Result<PagedResult<DepositSummaryDto>>>
{
    public async Task<Result<PagedResult<DepositSummaryDto>>> Handle(
        ListDepositsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Scope first, so filters, totalCount and paging only see this Property's deposits.
        var contracts = context
            .Contracts.AsNoTracking()
            .Where(c => c.PropertyId == request.PropertyId);
        if (request.ContractId is { } contractId)
        {
            contracts = contracts.Where(contract => contract.Id == contractId);
        }
        if (request.RoomId is { } roomId)
        {
            contracts = contracts.Where(contract => contract.RoomId == roomId);
        }
        var deposits = context.ContractDeposits.AsNoTracking().AsQueryable();
        if (request.Status is { } statusValue)
        {
            var status = DepositStatusExtensions.FromCanonicalValue(statusValue);
            deposits = deposits.Where(deposit => deposit.Status == status);
        }
        if (request.Method is { } method)
        {
            deposits = deposits.Where(deposit => deposit.Method == method);
        }
        if (request.CollectedFrom is { } from)
        {
            deposits = deposits.Where(deposit => deposit.CollectedOn >= from);
        }
        if (request.CollectedTo is { } to)
        {
            deposits = deposits.Where(deposit => deposit.CollectedOn <= to);
        }
        var rows =
            from deposit in deposits
            join contract in contracts on deposit.ContractId equals contract.Id
            join room in context.Rooms.AsNoTracking() on contract.RoomId equals room.Id
            select new
            {
                Deposit = deposit,
                ContractCode = contract.Code,
                contract.RoomId,
                RoomCode = room.Code.Value,
            };
        return await rows.OrderByDescending(row => row.Deposit.CollectedOn)
            .ThenByDescending(row => row.Deposit.Created)
            .ThenBy(row => row.Deposit.Id)
            .ToPagedResultAsync(
                request,
                row => new DepositSummaryDto(
                    row.Deposit.Id,
                    row.Deposit.ContractId,
                    row.ContractCode,
                    row.RoomId,
                    row.RoomCode,
                    row.Deposit.Amount,
                    row.Deposit.CollectedOn,
                    row.Deposit.Method,
                    row.Deposit.Reference,
                    row.Deposit.Status.ToCanonicalValue(),
                    row.Deposit.VoidReason,
                    row.Deposit.Created
                ),
                cancellationToken
            );
    }
}
