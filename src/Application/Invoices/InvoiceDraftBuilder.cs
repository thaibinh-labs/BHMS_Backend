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

namespace BHMS_Backend.Application.Invoices;

/// <summary>One Contract of a batch: the draft that was added, or why there is none.</summary>
internal sealed record DraftOutcome(
    Guid ContractId,
    string? ContractCode,
    Invoice? Invoice,
    InvoiceDraftFailureDto? Failure,
    SettlementStats? Stats = null
);

/// <summary>
/// Builds the base invoice draft of a month for each Contract: the rent and prepaid fees of
/// the month (and of any earlier unbilled month), plus the finalized arrears charges not yet
/// on an invoice.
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

    internal static async Task<IReadOnlyList<DraftOutcome>> BuildAsync(
        IApplicationDbContext context,
        Guid propertyId,
        DateOnly month,
        IReadOnlyList<Guid> contractIds,
        DateOnly today,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        bool settlement = false,
        Guid? actorId = null
    )
    {
        var contracts = await context
            .Contracts.Include(contract => contract.Members)
            .Include(contract => contract.Occupancies)
            .Where(contract =>
                contract.PropertyId == propertyId && contractIds.Contains(contract.Id)
            )
            .ToListAsync(cancellationToken);
        var rooms = await context
            .Rooms.AsNoTracking()
            .Where(room => contracts.Select(contract => contract.RoomId).Contains(room.Id))
            .ToDictionaryAsync(room => room.Id, room => room.Code.Value, cancellationToken);
        var tenantIds = contracts
            .Select(contract => contract.PrimaryHolder?.TenantId)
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
        var takenKeys = taken.ToHashSet(StringComparer.Ordinal);

        var outcomes = new List<DraftOutcome>();
        foreach (var contractId in contractIds)
        {
            var contract = contracts.SingleOrDefault(candidate => candidate.Id == contractId);
            if (contract is null)
            {
                outcomes.Add(
                    Fail(contractId, null, FailNotFound, BillingMessages.InvoiceContractNotFound)
                );
                continue;
            }
            if (settlement && contract.Status != ContractStatus.Ended)
            {
                outcomes.Add(
                    Fail(
                        contractId,
                        contract.Code,
                        FailNotEnded,
                        BillingMessages.InvoiceContractNotEnded
                    )
                );
                continue;
            }
            if (!settlement && contract.Status != ContractStatus.Active)
            {
                outcomes.Add(
                    Fail(
                        contractId,
                        contract.Code,
                        FailNotActive,
                        BillingMessages.InvoiceContractNotActive
                    )
                );
                continue;
            }
            if (invoiced.Contains(contractId))
            {
                outcomes.Add(
                    Fail(
                        contractId,
                        contract.Code,
                        FailAlreadyInvoiced,
                        BillingMessages.InvoiceSourceTaken
                    )
                );
                continue;
            }
            var chargeContract = ChargeInputs.ToChargeContract(contract);
            var lines = new List<InvoiceLine>();
            var missing = new List<string>();
            // A settlement invoice closes the month the Contract ended in.
            var last = settlement
                ? InvoiceValues.FirstOfMonth(contract.ActualEndDate ?? today)
                : month;
            var first = chargeContract.ChargeStart is { } start
                ? InvoiceValues.FirstOfMonth(start)
                : last;
            var ownAssignments = assignments
                .Where(assignment => assignment.ContractId == contractId)
                .ToList();
            SettlementStats? stats = null;
            if (settlement)
            {
                stats = await MoveOutSettlement.PrepareAsync(
                    context,
                    contract,
                    chargeContract,
                    services,
                    series,
                    versions,
                    ownAssignments,
                    takenKeys,
                    actorId,
                    now,
                    cancellationToken
                );
            }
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
                    services,
                    series,
                    versions,
                    ownAssignments,
                    takenKeys
                );
            }
            if (missing.Count > 0)
            {
                outcomes.Add(
                    new(
                        contractId,
                        contract.Code,
                        null,
                        new(
                            FailPriceMissing,
                            string.Format(
                                CultureInfo.CurrentCulture,
                                BillingMessages.InvoicePriceMissing,
                                string.Join(", ", missing.Distinct())
                            ),
                            [.. missing.Distinct()]
                        )
                    )
                );
                continue;
            }
            var arrears = charges
                .Where(charge =>
                    charge.ContractId == contractId
                    && charge.PeriodMonth <= last
                    && !takenKeys.Contains(InvoiceLine.ChargeKey(charge.Id))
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
                        services.SingleOrDefault(service => service.Id == charge.ServiceId)?.Name
                            ?? string.Empty
                    )
                );
            lines.AddRange(arrears);
            if (lines.Count == 0 && !settlement)
            {
                outcomes.Add(
                    Fail(
                        contractId,
                        contract.Code,
                        chargeContract.ChargeStart is null ? FailNoChargeableDays : FailNothing,
                        chargeContract.ChargeStart is null
                            ? BillingMessages.InvoiceNoChargeableDays
                            : BillingMessages.InvoiceNothingToInvoice
                    )
                );
                continue;
            }
            if (lines.Sum(line => line.Amount) <= 0 && !settlement)
            {
                outcomes.Add(
                    Fail(
                        contractId,
                        contract.Code,
                        FailNothing,
                        BillingMessages.InvoiceNothingToInvoice
                    )
                );
                continue;
            }
            if (settlement && lines.Sum(line => line.Amount) <= 0)
            {
                // Nothing is owed: the preparation still applies, but no settlement invoice.
                outcomes.Add(new(contractId, contract.Code, null, null, stats));
                continue;
            }
            var tenant = contract.PrimaryHolder is { } holder
                ? tenants.GetValueOrDefault(holder.TenantId)
                : null;
            if (tenant is null)
            {
                outcomes.Add(
                    Fail(
                        contractId,
                        contract.Code,
                        FailNotActive,
                        BillingMessages.InvoiceContractNotActive
                    )
                );
                continue;
            }
            var billingDay = contract.Terms.BillingDay;
            var due = billingDay is { } day ? InvoiceValues.NextBillingDay(today, day) : today;
            var invoice = Invoice.Draft(
                propertyId,
                contractId,
                contract.RoomId,
                last,
                new(
                    contract.Code,
                    rooms.GetValueOrDefault(contract.RoomId, string.Empty),
                    tenant.Id,
                    tenant.FullName,
                    tenant.Phone,
                    tenant.Email,
                    billingDay
                ),
                due,
                lines,
                now,
                settlement
            );
            context.Invoices.Add(invoice);
            foreach (var line in lines.Where(line => line.SourceKey is not null))
            {
                takenKeys.Add(line.SourceKey!);
            }
            outcomes.Add(new(contractId, contract.Code, invoice, null, stats));
        }
        return outcomes;
    }

    internal static void AddMonth(
        List<InvoiceLine> lines,
        List<string> missing,
        DateOnly month,
        Contract contract,
        ChargeContract chargeContract,
        IReadOnlyList<ServiceDefinition> services,
        IReadOnlyList<ServicePolicySeries> series,
        IReadOnlyList<ServicePolicyVersion> versions,
        IReadOnlyList<ContractServiceAssignment> assignments,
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
        var policies = services
            .Select(service =>
            {
                var (assignment, chosen, version) = PolicyResolver.Pick(
                    service,
                    series,
                    versions,
                    assignments,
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
        var fees = PrepaidCalculator.Fees(month, chargeContract, policies, occupants);
        missing.AddRange(
            fees.MissingPrice.Select(id => services.Single(service => service.Id == id).Name)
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
                    services.Single(service => service.Id == fee.ServiceId).Name,
                    fee.Method!.Value.ToCanonicalValue(),
                    fee.Quantity,
                    fee.UnitAmount,
                    fee.Amount,
                    JsonSerializer.Serialize(fee.Breakdown)
                )
            );
        }
    }

    private static DraftOutcome Fail(
        Guid contractId,
        string? code,
        string failure,
        string message
    ) => new(contractId, code, null, new(failure, message, []));
}
