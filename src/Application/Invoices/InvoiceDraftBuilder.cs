using System.Globalization;
using System.Text.Json;
using BHMS_Backend.Application.Billing.Assignments;
using BHMS_Backend.Application.Billing.Charges;
using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Invoices;

/// <summary>One Contract of a batch: the draft that was added, or why there is none.</summary>
internal sealed record DraftOutcome(
    Guid ContractId,
    string? ContractCode,
    Invoice? Invoice,
    InvoiceDraftFailureDto? Failure,
    SettlementStats? Stats = null
)
{
    internal bool ContractNotFound => Failure?.Code == InvoiceDraftBuilder.FailNotFound;
}

/// <summary>The services, prices and assignments the charges of a Property are priced from.</summary>
internal sealed record BillingPolicies(
    IReadOnlyList<ServiceDefinition> Services,
    IReadOnlyList<ServicePolicySeries> Series,
    IReadOnlyList<ServicePolicyVersion> Versions,
    IReadOnlyList<ContractServiceAssignment> Assignments
)
{
    internal BillingPolicies ForContract(Guid contractId) =>
        this with
        {
            Assignments = [.. Assignments.Where(assignment => assignment.ContractId == contractId)],
        };
}

/// <summary>
/// Builds invoice drafts. A monthly draft holds the rent and prepaid fees of the month (and of
/// any earlier unbilled month) plus the finalized arrears charges not yet on an invoice. A
/// settlement draft closes the month a Contract ended in, after <see cref="MoveOutSettlement"/>
/// has freed what the move-out changes.
/// </summary>
internal static class InvoiceDraftBuilder
{
    internal const string FailNotFound = "contract_not_found";
    internal const string FailNotActive = "contract_not_active";
    internal const string FailNotEnded = "contract_not_ended";
    internal const string FailAlreadyInvoiced = "already_invoiced";
    internal const string FailNoChargeableDays = "no_chargeable_days";
    internal const string FailPriceMissing = "price_missing";
    internal const string FailNothing = "nothing_to_invoice";
    internal const string FailNoPrimaryHolder = "no_primary_holder";

    private sealed record Sources(
        Dictionary<Guid, Contract> Contracts,
        Dictionary<Guid, string> Rooms,
        Dictionary<Guid, Tenant> Tenants,
        BillingPolicies Policies,
        List<FinalizedCharge> Charges,
        HashSet<string> TakenKeys,
        HashSet<Guid> Invoiced
    );

    internal static async Task<IReadOnlyList<DraftOutcome>> BuildMonthlyAsync(
        IApplicationDbContext context,
        Guid propertyId,
        DateOnly month,
        IReadOnlyList<Guid> contractIds,
        DateOnly today,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var sources = await LoadAsync(
            context,
            propertyId,
            contractIds,
            settlement: false,
            month,
            cancellationToken
        );
        var outcomes = new List<DraftOutcome>();
        foreach (var contractId in contractIds)
        {
            if (!sources.Contracts.TryGetValue(contractId, out var contract))
            {
                outcomes.Add(NotFound(contractId));
                continue;
            }
            if (contract.Status != ContractStatus.Active)
            {
                outcomes.Add(
                    Fail(contract, FailNotActive, BillingMessages.InvoiceContractNotActive)
                );
                continue;
            }
            if (sources.Invoiced.Contains(contractId))
            {
                outcomes.Add(
                    Fail(contract, FailAlreadyInvoiced, BillingMessages.InvoiceSourceTaken)
                );
                continue;
            }
            var chargeContract = ChargeInputs.ToChargeContract(contract);
            var lines = MonthLines(contract, chargeContract, month, sources, out var missing);
            if (missing.Count > 0)
            {
                outcomes.Add(PriceMissing(contract, missing));
                continue;
            }
            lines.AddRange(ArrearsLines(contractId, month, sources));
            if (lines.Count == 0 && chargeContract.ChargeStart is null)
            {
                outcomes.Add(
                    Fail(contract, FailNoChargeableDays, BillingMessages.InvoiceNoChargeableDays)
                );
                continue;
            }
            if (lines.Sum(line => line.Amount) <= 0)
            {
                outcomes.Add(Fail(contract, FailNothing, BillingMessages.InvoiceNothingToInvoice));
                continue;
            }
            if (HolderOf(contract, sources) is not { } tenant)
            {
                outcomes.Add(
                    Fail(contract, FailNoPrimaryHolder, BillingMessages.InvoiceNoPrimaryHolder)
                );
                continue;
            }
            var invoice = Invoice.Draft(
                propertyId,
                contractId,
                contract.RoomId,
                month,
                SnapshotOf(contract, tenant, sources),
                DueDateOf(contract, today),
                lines,
                now
            );
            outcomes.Add(Add(context, invoice, contract, sources, stats: null));
        }
        return outcomes;
    }

    internal static async Task<DraftOutcome> BuildSettlementAsync(
        IApplicationDbContext context,
        Guid propertyId,
        Guid contractId,
        DateOnly today,
        DateTimeOffset now,
        Guid? actorId,
        CancellationToken cancellationToken
    )
    {
        var sources = await LoadAsync(
            context,
            propertyId,
            [contractId],
            settlement: true,
            default,
            cancellationToken
        );
        if (!sources.Contracts.TryGetValue(contractId, out var contract))
        {
            return NotFound(contractId);
        }
        if (contract.Status != ContractStatus.Ended)
        {
            return Fail(contract, FailNotEnded, BillingMessages.InvoiceContractNotEnded);
        }
        if (sources.Invoiced.Contains(contractId))
        {
            return Fail(contract, FailAlreadyInvoiced, BillingMessages.InvoiceSourceTaken);
        }
        var chargeContract = ChargeInputs.ToChargeContract(contract);
        var stats = await MoveOutSettlement.PrepareAsync(
            context,
            contract,
            chargeContract,
            sources.Policies.ForContract(contractId),
            sources.TakenKeys,
            actorId,
            now,
            cancellationToken
        );
        var month = InvoiceValues.FirstOfMonth(contract.ActualEndDate ?? today);
        var lines = MonthLines(contract, chargeContract, month, sources, out var missing);
        if (missing.Count > 0)
        {
            return PriceMissing(contract, missing);
        }
        lines.AddRange(ArrearsLines(contractId, month, sources));
        if (lines.Sum(line => line.Amount) <= 0)
        {
            // Nothing is owed: the preparation still applies, but no settlement invoice.
            return new(contractId, contract.Code, null, null, stats);
        }
        if (HolderOf(contract, sources) is not { } tenant)
        {
            return Fail(contract, FailNoPrimaryHolder, BillingMessages.InvoiceNoPrimaryHolder);
        }
        var invoice = Invoice.DraftSettlement(
            propertyId,
            contractId,
            contract.RoomId,
            month,
            SnapshotOf(contract, tenant, sources),
            DueDateOf(contract, today),
            lines,
            now
        );
        return Add(context, invoice, contract, sources, stats);
    }

    internal static void AddMonth(
        List<InvoiceLine> lines,
        List<string> missing,
        DateOnly month,
        Contract contract,
        ChargeContract chargeContract,
        BillingPolicies policies,
        HashSet<string> takenKeys
    )
    {
        var rent = PrepaidCalculator.Rent(month, chargeContract, contract.Terms.RentAmount);
        if (rent is not null && !takenKeys.Contains(InvoiceLine.RentKey(contract.Id, month)))
        {
            lines.Add(
                InvoiceLine.Rent(
                    contract.Id,
                    month,
                    rent.UnitAmount,
                    rent.Amount,
                    JsonSerializer.Serialize(rent.Breakdown)
                )
            );
        }
        var chargePolicies = policies
            .Services.Select(service =>
            {
                var (assignment, chosen, version) = PolicyResolver.Pick(
                    service,
                    policies.Series,
                    policies.Versions,
                    policies.Assignments,
                    month
                );
                return (service, assignment, chosen, version);
            })
            .Where(pick => pick.chosen?.Timing == ChargeTiming.Prepaid)
            .Select(pick => new ChargePolicy(
                pick.service.Id,
                pick.service.Category,
                pick.chosen?.Id,
                pick.version,
                pick.assignment?.Choice == AssignmentChoice.NotApplicable
            ))
            .ToList();
        // After closure, the stays that were open when the Contract ended.
        var occupants =
            contract.Status == ContractStatus.Ended
                ? contract.Occupancies.Count(stay =>
                    stay.Status == OccupancyStatus.Ended && stay.EndDate == contract.ActualEndDate
                )
                : contract.Occupancies.Count(stay =>
                    stay.Status is OccupancyStatus.Active or OccupancyStatus.Planned
                );
        var fees = PrepaidCalculator.Fees(month, chargeContract, chargePolicies, occupants);
        missing.AddRange(
            fees.MissingPrice.Select(id =>
                policies.Services.Single(service => service.Id == id).Name
            )
        );
        foreach (var fee in fees.Charges)
        {
            if (
                takenKeys.Contains(InvoiceLine.PrepaidKey(contract.Id, fee.ServiceId!.Value, month))
            )
            {
                continue;
            }
            lines.Add(
                InvoiceLine.Prepaid(
                    contract.Id,
                    month,
                    fee.ServiceId!.Value,
                    fee.SeriesId!.Value,
                    fee.VersionId!.Value,
                    policies.Services.Single(service => service.Id == fee.ServiceId).Name,
                    fee.Method!.Value.ToCanonicalValue(),
                    fee.Quantity,
                    fee.UnitAmount,
                    fee.Amount,
                    JsonSerializer.Serialize(fee.Breakdown)
                )
            );
        }
    }

    private static async Task<Sources> LoadAsync(
        IApplicationDbContext context,
        Guid propertyId,
        IReadOnlyList<Guid> contractIds,
        bool settlement,
        DateOnly month,
        CancellationToken cancellationToken
    )
    {
        var contracts = await context
            .Contracts.Include(contract => contract.Members)
            .Include(contract => contract.Occupancies)
            .Where(contract =>
                contract.PropertyId == propertyId && contractIds.Contains(contract.Id)
            )
            .ToDictionaryAsync(contract => contract.Id, cancellationToken);
        var roomIds = contracts.Values.Select(contract => contract.RoomId).Distinct().ToArray();
        var rooms = await context
            .Rooms.AsNoTracking()
            .Where(room => roomIds.Contains(room.Id))
            .ToDictionaryAsync(room => room.Id, room => room.Code.Value, cancellationToken);
        var tenantIds = contracts
            .Values.Select(contract => contract.PrimaryHolder?.TenantId)
            .OfType<Guid>()
            .ToArray();
        var tenants = await context
            .Tenants.AsNoTracking()
            .Where(tenant => tenantIds.Contains(tenant.Id))
            .ToDictionaryAsync(tenant => tenant.Id, cancellationToken);
        var services = await context
            .Services.AsNoTracking()
            .Where(service => service.PropertyId == propertyId)
            .ToListAsync(cancellationToken);
        var series = await context
            .PolicySeries.AsNoTracking()
            .Where(candidate => candidate.PropertyId == propertyId)
            .ToListAsync(cancellationToken);
        var versions = await context
            .PolicyVersions.AsNoTracking()
            .Where(candidate =>
                candidate.PropertyId == propertyId && candidate.Status == PolicyVersionStatus.Active
            )
            .ToListAsync(cancellationToken);
        var assignments = await context
            .ContractServiceAssignments.AsNoTracking()
            .Where(assignment => contractIds.Contains(assignment.ContractId))
            .ToListAsync(cancellationToken);
        var invoicedQuery = context
            .Invoices.AsNoTracking()
            .Where(invoice =>
                contractIds.Contains(invoice.ContractId)
                && invoice.Status != InvoiceStatus.Cancelled
                && invoice.IsSettlement == settlement
            );
        if (!settlement)
        {
            invoicedQuery = invoicedQuery.Where(invoice => invoice.Month == month);
        }
        var invoiced = await invoicedQuery
            .Select(invoice => invoice.ContractId)
            .ToListAsync(cancellationToken);
        var charges = await context
            .FinalizedCharges.AsNoTracking()
            .Where(charge =>
                contractIds.Contains(charge.ContractId)
                && (settlement || charge.PeriodMonth < month)
            )
            .ToListAsync(cancellationToken);
        var taken = await context
            .InvoiceLines.AsNoTracking()
            .Where(line =>
                line.IsSourceActive
                && line.SourceKey != null
                && context.Invoices.Any(invoice =>
                    invoice.Id == line.InvoiceId && contractIds.Contains(invoice.ContractId)
                )
            )
            .Select(line => line.SourceKey!)
            .ToListAsync(cancellationToken);
        return new(
            contracts,
            rooms,
            tenants,
            new(services, series, versions, assignments),
            charges,
            taken.ToHashSet(StringComparer.Ordinal),
            invoiced.ToHashSet()
        );
    }

    /// <summary>The rent and prepaid lines from the first chargeable month up to the month.</summary>
    private static List<InvoiceLine> MonthLines(
        Contract contract,
        ChargeContract chargeContract,
        DateOnly last,
        Sources sources,
        out List<string> missing
    )
    {
        var lines = new List<InvoiceLine>();
        missing = [];
        var first = chargeContract.ChargeStart is { } start
            ? InvoiceValues.FirstOfMonth(start)
            : last;
        var policies = sources.Policies.ForContract(contract.Id);
        for (
            var current = first > last ? last : first;
            current <= last;
            current = current.AddMonths(1)
        )
        {
            AddMonth(
                lines,
                missing,
                current,
                contract,
                chargeContract,
                policies,
                sources.TakenKeys
            );
        }
        return lines;
    }

    private static IEnumerable<InvoiceLine> ArrearsLines(
        Guid contractId,
        DateOnly last,
        Sources sources
    ) =>
        sources
            .Charges.Where(charge =>
                charge.ContractId == contractId
                && charge.PeriodMonth <= last
                && !sources.TakenKeys.Contains(InvoiceLine.ChargeKey(charge.Id))
            )
            .OrderBy(charge => charge.PeriodMonth)
            .Select(charge =>
                InvoiceLine.Arrears(
                    new(
                        charge.Id,
                        charge.PeriodMonth,
                        charge.ServiceId,
                        charge.SeriesId,
                        charge.PolicyVersionId,
                        charge.Method.ToCanonicalValue(),
                        charge.Quantity,
                        charge.UnitPrice ?? charge.FixedAmount,
                        charge.Amount,
                        charge.Breakdown
                    ),
                    sources
                        .Policies.Services.SingleOrDefault(service =>
                            service.Id == charge.ServiceId
                        )
                        ?.Name
                        ?? string.Empty
                )
            )
            .ToList();

    private static Tenant? HolderOf(Contract contract, Sources sources) =>
        contract.PrimaryHolder is { } holder
            ? sources.Tenants.GetValueOrDefault(holder.TenantId)
            : null;

    private static InvoiceSnapshot SnapshotOf(Contract contract, Tenant tenant, Sources sources) =>
        new(
            contract.Code,
            sources.Rooms.GetValueOrDefault(contract.RoomId, string.Empty),
            tenant.Id,
            tenant.FullName,
            tenant.Phone,
            tenant.Email,
            contract.Terms.BillingDay
        );

    private static DateOnly DueDateOf(Contract contract, DateOnly today) =>
        contract.Terms.BillingDay is { } day ? InvoiceValues.NextBillingDay(today, day) : today;

    private static DraftOutcome Add(
        IApplicationDbContext context,
        Invoice invoice,
        Contract contract,
        Sources sources,
        SettlementStats? stats
    )
    {
        context.Invoices.Add(invoice);
        foreach (var line in invoice.Lines.Where(line => line.SourceKey is not null))
        {
            sources.TakenKeys.Add(line.SourceKey!);
        }
        return new(contract.Id, contract.Code, invoice, null, stats);
    }

    private static DraftOutcome NotFound(Guid contractId) =>
        new(contractId, null, null, new(FailNotFound, BillingMessages.InvoiceContractNotFound, []));

    private static DraftOutcome Fail(Contract contract, string failure, string message) =>
        new(contract.Id, contract.Code, null, new(failure, message, []));

    private static DraftOutcome PriceMissing(Contract contract, List<string> missing)
    {
        var services = missing.Distinct().ToList();
        return new(
            contract.Id,
            contract.Code,
            null,
            new(
                FailPriceMissing,
                string.Format(
                    CultureInfo.CurrentCulture,
                    BillingMessages.InvoicePriceMissing,
                    string.Join(", ", services)
                ),
                [.. services]
            )
        );
    }
}
