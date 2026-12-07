using BHMS_Backend.Application.Billing.Services;
using BHMS_Backend.Application.Billing.Services.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Contracts;
using BHMS_Backend.Application.Invoices;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Billing.Assignments.Commands.SetContractServiceAssignment;

public sealed class SetContractServiceAssignmentCommandHandler(
    IApplicationDbContext context,
    IAuditScope audit
) : IRequestHandler<SetContractServiceAssignmentCommand, Result<ServiceAssignmentDto>>
{
    public async Task<Result<ServiceAssignmentDto>> Handle(
        SetContractServiceAssignmentCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context.Contracts.FindInPropertyAsync(
            request.PropertyId,
            request.ContractId,
            cancellationToken
        );
        if (loaded.IsFailure)
        {
            return Result<ServiceAssignmentDto>.Failure(loaded.Error);
        }
        var contract = loaded.Value;
        if (
            contract.Status
            is not (
                ContractStatus.Draft
                or ContractStatus.PendingSignature
                or ContractStatus.Active
            )
        )
        {
            return Result<ServiceAssignmentDto>.Failure(ServiceErrors.Lifecycle());
        }
        var service = await context.Services.FindServiceAsync(
            request.PropertyId,
            request.ServiceId,
            cancellationToken
        );
        if (service.IsFailure)
        {
            return Result<ServiceAssignmentDto>.Failure(service.Error);
        }
        ContractServiceAssignment.TryParseChoice(request.Choice, out var choice);
        ServicePolicySeries? series = null;
        if (request.SeriesId is { } seriesId)
        {
            var found = await context.PolicySeries.FindSeriesAsync(
                request.PropertyId,
                request.ServiceId,
                seriesId,
                cancellationToken
            );
            if (found.IsFailure)
            {
                return Result<ServiceAssignmentDto>.Failure(found.Error);
            }
            series = found.Value;
        }
        ServicePolicyVersion.TryParseMonth(request.StartMonth, out var month);
        var lockedFrom = await context
            .ContractChargeFinalizations.Where(mark =>
                mark.ContractId == contract.Id && mark.PeriodMonth >= month
            )
            .MaxAsync(mark => (DateOnly?)mark.PeriodMonth, cancellationToken);
        var billedFrom = await InvoiceLocks.ContractLockedFromAsync(
            context,
            contract.Id,
            month,
            cancellationToken
        );
        lockedFrom =
            lockedFrom is { } a && billedFrom is { } b ? (a > b ? a : b) : lockedFrom ?? billedFrom;
        if (lockedFrom is { } locked)
        {
            return Result<ServiceAssignmentDto>.Failure(ServiceErrors.MonthLocked(locked));
        }

        var assignment = ContractServiceAssignment.Create(
            request.PropertyId,
            contract.Id,
            series,
            service.Value.Id,
            month,
            choice,
            request.Reason
        );
        context.ContractServiceAssignments.Add(assignment);
        audit.Change([
            ServiceAuditDefinitions.Code.Change(null, service.Value.Code.Value),
            ServiceAuditDefinitions.StartMonth.Change(null, request.StartMonth),
            ServiceAuditDefinitions.Choice.Change(null, request.Choice),
        ]);
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceAssignmentDto>.Success(
            new ServiceAssignmentDto(
                assignment.Id,
                assignment.ServiceId,
                request.StartMonth,
                request.Choice,
                series?.Id,
                series?.Name,
                assignment.Reason,
                assignment.Created
            )
        );
    }
}
