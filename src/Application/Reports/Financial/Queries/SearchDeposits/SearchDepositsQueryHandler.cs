using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Reports.Financial.Queries.SearchDeposits;

public sealed class SearchDepositsQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<SearchDepositsQuery, Result<ReportPage<DepositRowDto>>>
{
    private sealed class Source
    {
        public required Guid Id { get; init; }
        public required Guid PropertyId { get; init; }
        public required string PropertyCode { get; init; }
        public required string PropertyOrder { get; init; }
        public required Guid ContractId { get; init; }
        public required string ContractCode { get; init; }
        public required ContractStatus ContractStatus { get; init; }
        public required Guid RoomId { get; init; }
        public required string RoomCode { get; init; }
        public required DateOnly CollectedOn { get; init; }
        public required string Method { get; init; }
        public required long Amount { get; init; }
        public required DepositStatus Status { get; init; }
    }

    public async Task<Result<ReportPage<DepositRowDto>>> Handle(
        SearchDepositsQuery request,
        CancellationToken cancellationToken
    )
    {
        var page = await ReportPaging.ReadAsync(
            context,
            timeProvider,
            access,
            request,
            scope =>
            {
                var contracts = scope.Apply(
                    context.Contracts.AsNoTracking(),
                    contract => contract.PropertyId
                );
                if (request.ContractId is { } contractId)
                {
                    contracts = contracts.Where(contract => contract.Id == contractId);
                }
                if (request.RoomId is { } roomId)
                {
                    contracts = contracts.Where(contract => contract.RoomId == roomId);
                }
                return (
                    from deposit in context
                        .ContractDeposits.AsNoTracking()
                        .Where(deposit => deposit.Status == DepositStatus.Held)
                    join contract in contracts on deposit.ContractId equals contract.Id
                    join property in context.Properties.AsNoTracking()
                        on contract.PropertyId equals property.Id
                    join room in context.Rooms.AsNoTracking() on contract.RoomId equals room.Id
                    select new Source
                    {
                        Id = deposit.Id,
                        PropertyId = contract.PropertyId,
                        PropertyCode = property.Code.Value,
                        PropertyOrder = property.Code.NormalizedValue,
                        ContractId = contract.Id,
                        ContractCode = contract.Code,
                        ContractStatus = contract.Status,
                        RoomId = contract.RoomId,
                        RoomCode = room.Code.Value,
                        CollectedOn = deposit.CollectedOn,
                        Method = deposit.Method,
                        Amount = deposit.Amount,
                        Status = deposit.Status,
                    }
                )
                    .OrderBy(row => row.PropertyOrder)
                    .ThenBy(row => row.PropertyId)
                    .ThenByDescending(row => row.CollectedOn)
                    .ThenBy(row => row.Id);
            },
            row => row,
            row => new DepositRowDto(
                row.Id,
                row.PropertyId,
                row.PropertyCode,
                row.ContractId,
                row.ContractCode,
                row.ContractStatus.ToCanonicalValue(),
                row.RoomId,
                row.RoomCode,
                row.CollectedOn,
                row.Method,
                row.Amount,
                row.Status.ToCanonicalValue()
            ),
            cancellationToken
        );
        if (page.IsFailure || request.GeneratedAt is not { } since)
        {
            return page;
        }
        var changed = await SourceChanges.DepositsAsync(
            context,
            ReportScope.Resolve(request.PropertyIds, access.Scope),
            since,
            cancellationToken
        );
        return Result<ReportPage<DepositRowDto>>.Success(page.Value with { OutOfDate = changed });
    }
}
