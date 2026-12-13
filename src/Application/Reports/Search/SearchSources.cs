using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Invoices;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Reports.Search;

/// <summary>
/// One query pair (count, then a bounded page) per kind. Each kind reads only the Properties of
/// the scope it is given, before any filter, count or paging.
/// </summary>
internal static class SearchSources
{
    private const int MaxNarrowDebtProperties = 10;

    internal const string MatchCode = "code";
    internal const string MatchName = "name";
    internal const string MatchPhone = "phone";
    internal const string MatchDocumentNumber = "documentNumber";
    internal const string MatchRecipient = "recipient";

    internal static async Task<SearchGroupDto> RoomsAsync(
        IApplicationDbContext context,
        ReportScope scope,
        SearchTerm term,
        int size,
        CancellationToken cancellationToken
    )
    {
        var code = SearchTerm.Contains(term.Code);
        var rooms =
            from room in scope.Apply(context.Rooms.AsNoTracking(), room => room.PropertyId)
            where EF.Functions.Like(room.NormalizedCode, code)
            join property in context.Properties.AsNoTracking() on room.PropertyId equals property.Id
            select new
            {
                Room = room,
                PropertyCode = property.Code.Value,
                PropertyOrder = property.Code.NormalizedValue,
                IsExact = room.NormalizedCode == term.Code,
            };
        var total = await rooms.CountAsync(cancellationToken);
        var page =
            total == 0
                ? []
                : await rooms
                    .OrderByDescending(row => row.IsExact)
                    .ThenBy(row => row.PropertyOrder)
                    .ThenBy(row => row.Room.NormalizedCode)
                    .ThenBy(row => row.Room.Id)
                    .Take(size)
                    .ToListAsync(cancellationToken);
        return new(
            SearchKinds.Room,
            total,
            [
                .. page.Select(row => new SearchItemDto(
                    SearchKinds.Room,
                    row.Room.Id,
                    row.Room.PropertyId,
                    row.PropertyCode,
                    row.Room.Code.Value,
                    row.Room.Code.Value,
                    row.Room.Code.Value,
                    row.Room.Status.ToCanonicalValue(),
                    MatchCode,
                    row.IsExact
                )),
            ]
        );
    }

    internal static async Task<SearchGroupDto> ContractsAsync(
        IApplicationDbContext context,
        ReportScope scope,
        SearchTerm term,
        int size,
        CancellationToken cancellationToken
    )
    {
        var code = SearchTerm.Contains(term.Code);
        var contracts =
            from contract in scope.Apply(
                context.Contracts.AsNoTracking(),
                contract => contract.PropertyId
            )
            where EF.Functions.Like(contract.NormalizedCode, code)
            join property in context.Properties.AsNoTracking()
                on contract.PropertyId equals property.Id
            join room in context.Rooms.AsNoTracking() on contract.RoomId equals room.Id
            select new
            {
                contract.Id,
                contract.PropertyId,
                contract.Code,
                contract.Status,
                PropertyCode = property.Code.Value,
                PropertyOrder = property.Code.NormalizedValue,
                RoomCode = room.Code.Value,
                IsExact = contract.NormalizedCode == term.Code,
            };
        var total = await contracts.CountAsync(cancellationToken);
        var page =
            total == 0
                ? []
                : await contracts
                    .OrderByDescending(row => row.IsExact)
                    .ThenBy(row => row.PropertyOrder)
                    .ThenBy(row => row.Code)
                    .ThenBy(row => row.Id)
                    .Take(size)
                    .ToListAsync(cancellationToken);
        return new(
            SearchKinds.Contract,
            total,
            [
                .. page.Select(row => new SearchItemDto(
                    SearchKinds.Contract,
                    row.Id,
                    row.PropertyId,
                    row.PropertyCode,
                    row.Code,
                    row.Code,
                    row.RoomCode,
                    row.Status.ToCanonicalValue(),
                    MatchCode,
                    row.IsExact
                )),
            ]
        );
    }

    internal static async Task<SearchGroupDto> InvoicesAsync(
        IApplicationDbContext context,
        ReportScope scope,
        SearchTerm term,
        int size,
        CancellationToken cancellationToken
    )
    {
        var code = SearchTerm.Contains(term.Code);
        var invoices =
            from invoice in scope.Apply(
                context.Invoices.AsNoTracking(),
                invoice => invoice.PropertyId
            )
            where EF.Functions.Like(invoice.NormalizedCode, code)
            join property in context.Properties.AsNoTracking()
                on invoice.PropertyId equals property.Id
            select new
            {
                invoice.Id,
                invoice.PropertyId,
                Code = invoice.Code!,
                invoice.RoomCode,
                invoice.Status,
                PropertyCode = property.Code.Value,
                PropertyOrder = property.Code.NormalizedValue,
                IsExact = invoice.NormalizedCode == term.Code,
            };
        var total = await invoices.CountAsync(cancellationToken);
        var page =
            total == 0
                ? []
                : await invoices
                    .OrderByDescending(row => row.IsExact)
                    .ThenBy(row => row.PropertyOrder)
                    .ThenBy(row => row.Code)
                    .ThenBy(row => row.Id)
                    .Take(size)
                    .ToListAsync(cancellationToken);
        return new(
            SearchKinds.Invoice,
            total,
            [
                .. page.Select(row => new SearchItemDto(
                    SearchKinds.Invoice,
                    row.Id,
                    row.PropertyId,
                    row.PropertyCode,
                    row.Code,
                    row.Code,
                    row.RoomCode,
                    row.Status.ToCanonicalValue(),
                    MatchCode,
                    row.IsExact
                )),
            ]
        );
    }

    /// <summary>
    /// Issued invoices that still owe money, found by their own code, the Contract or Room code or
    /// the recipient's name. Overdue and settlement state are derived from the allocations now.
    /// </summary>
    internal static async Task<SearchGroupDto> DebtAsync(
        IApplicationDbContext context,
        ReportScope scope,
        SearchTerm term,
        string? state,
        DateOnly today,
        int size,
        CancellationToken cancellationToken
    )
    {
        var code = SearchTerm.Contains(term.Code);
        var name = SearchTerm.Contains(term.Name);
        var invoices = scope
            .Apply(context.Invoices.AsNoTracking(), invoice => invoice.PropertyId)
            .Where(invoice =>
                invoice.Status == InvoiceStatus.Issued
                && (
                    EF.Functions.Like(invoice.NormalizedCode, code)
                    || EF.Functions.Like(invoice.NormalizedContractCode, code)
                    || EF.Functions.Like(invoice.NormalizedRoomCode, code)
                    || context.Tenants.Any(tenant =>
                        tenant.Id == invoice.RecipientTenantId
                        && EF.Functions.Like(tenant.NormalizedFullName, name)
                    )
                )
            );
        // The trigram indexes make the text filter cheap, so a narrow scope sums only the
        // allocations of its matching invoices; a wide one groups every allocation once instead.
        // shortcut: ten Properties is where the benchmark crosses over, revisit with real volumes.
        var balances =
            scope.IsGlobal || scope.PropertyIds.Count > MaxNarrowDebtProperties
                ? InvoiceBalances.OfScan(context, invoices)
                : InvoiceBalances.Of(context, invoices);
        var open = balances.Where(row => row.Total > row.Paid);
        open = state switch
        {
            SearchDebtStates.Overdue => open.Where(row => row.Invoice.DueDate < today),
            SearchDebtStates.Unpaid => open.Where(row => row.Paid <= 0),
            SearchDebtStates.PartiallyPaid => open.Where(row => row.Paid > 0),
            _ => open,
        };
        var total = await open.CountAsync(cancellationToken);
        var page =
            total == 0
                ? []
                : await (
                    from row in open
                    join property in context.Properties.AsNoTracking()
                        on row.Invoice.PropertyId equals property.Id
                    orderby row.Invoice.DueDate, row.Invoice.Code, row.Invoice.Id
                    select new
                    {
                        row.Invoice.Id,
                        row.Invoice.PropertyId,
                        Code = row.Invoice.Code!,
                        row.Invoice.RoomCode,
                        row.Invoice.DueDate,
                        row.Invoice.RecipientName,
                        row.Total,
                        row.Paid,
                        PropertyCode = property.Code.Value,
                        IsExact = row.Invoice.NormalizedCode == term.Code,
                        CodeMatch = EF.Functions.Like(row.Invoice.NormalizedCode, code)
                            || EF.Functions.Like(row.Invoice.NormalizedContractCode, code)
                            || EF.Functions.Like(row.Invoice.NormalizedRoomCode, code),
                    }
                )
                    .Take(size)
                    .ToListAsync(cancellationToken);
        return new(
            SearchKinds.Debt,
            total,
            [
                .. page.Select(row =>
                {
                    var outstanding = InvoiceSettlement.Outstanding(row.Total, row.Paid);
                    return new SearchItemDto(
                        SearchKinds.Debt,
                        row.Id,
                        row.PropertyId,
                        row.PropertyCode,
                        row.Code,
                        row.Code,
                        row.RoomCode,
                        InvoiceSettlement.StatusOf(row.Total, row.Paid).ToCanonicalValue(),
                        row.CodeMatch ? MatchCode : MatchRecipient,
                        row.IsExact,
                        IsOverdue: InvoiceSettlement.IsOverdue(outstanding, row.DueDate, today),
                        Outstanding: outstanding,
                        DueDate: row.DueDate
                    );
                }),
            ]
        );
    }

    /// <summary>
    /// Tenants with an active link in <paramref name="visible"/>, matched by name, phone or, only
    /// at Properties in <paramref name="sensitive"/>, document number. The phone is whole only for
    /// a reader with sensitive access or for the current primary holder of a live Contract there.
    /// </summary>
    internal static async Task<SearchGroupDto> TenantsAsync(
        IApplicationDbContext context,
        ReportScope visible,
        ReportScope sensitive,
        SearchTerm term,
        int size,
        CancellationToken cancellationToken
    )
    {
        var links = visible.Apply(
            context.TenantPropertyLinks.AsNoTracking().Where(link => link.EndedAt == null),
            link => link.PropertyId
        );
        var sensitiveLinks = sensitive.Apply(
            context.TenantPropertyLinks.AsNoTracking().Where(link => link.EndedAt == null),
            link => link.PropertyId
        );
        var liveContracts = visible
            .Apply(context.Contracts.AsNoTracking(), contract => contract.PropertyId)
            .Where(contract =>
                contract.Status == ContractStatus.Active
                || contract.Status == ContractStatus.PendingSignature
            );
        var name = term.Name;
        var nameLike = SearchTerm.Contains(name);
        var phone = term.Phone;
        var phoneLike = phone is null ? null : SearchTerm.Contains(phone);
        var number = term.DocumentNumber;
        var canMatchNumber = !sensitive.IsEmpty;

        var tenants = context
            .Tenants.AsNoTracking()
            .Where(tenant => links.Any(link => link.TenantId == tenant.Id))
            .Where(tenant =>
                EF.Functions.Like(tenant.NormalizedFullName, nameLike)
                || (phoneLike != null && EF.Functions.Like(tenant.NormalizedPhone, phoneLike))
                || (
                    canMatchNumber
                    && tenant.IdentityDocument != null
                    && tenant.IdentityDocument.NormalizedNumber == number
                    && sensitiveLinks.Any(link => link.TenantId == tenant.Id)
                )
            );
        var total = await tenants.CountAsync(cancellationToken);
        var page =
            total == 0
                ? []
                : await tenants
                    .OrderBy(tenant => tenant.NormalizedFullName)
                    .ThenBy(tenant => tenant.Id)
                    .Take(size)
                    .Select(tenant => new
                    {
                        tenant.Id,
                        tenant.FullName,
                        tenant.Status,
                        tenant.Phone,
                        tenant.NormalizedPhone,
                        tenant.NormalizedFullName,
                        PropertyId = links
                            .Where(link => link.TenantId == tenant.Id)
                            .OrderBy(link => link.PropertyId)
                            .Select(link => link.PropertyId)
                            .First(),
                        NameMatch = EF.Functions.Like(tenant.NormalizedFullName, nameLike),
                        PhoneMatch = phoneLike != null
                            && EF.Functions.Like(tenant.NormalizedPhone, phoneLike),
                        HoldsSensitive = canMatchNumber
                            && sensitiveLinks.Any(link => link.TenantId == tenant.Id),
                        IsCurrentPrimary = context.ContractMembers.Any(member =>
                            member.TenantId == tenant.Id
                            && member.Role == ContractMemberRole.PrimaryContractHolder
                            && liveContracts.Any(contract => contract.Id == member.ContractId)
                        ),
                    })
                    .ToListAsync(cancellationToken);
        var propertyIds = page.Select(row => row.PropertyId).Distinct().ToArray();
        var propertyCodes =
            propertyIds.Length == 0
                ? []
                : await context
                    .Properties.AsNoTracking()
                    .Where(property => propertyIds.Contains(property.Id))
                    .ToDictionaryAsync(
                        property => property.Id,
                        property => property.Code.Value,
                        cancellationToken
                    );
        return new(
            SearchKinds.Tenant,
            total,
            [
                .. page.Select(row =>
                {
                    var matchedOn =
                        row.NameMatch ? MatchName
                        : row.PhoneMatch ? MatchPhone
                        : MatchDocumentNumber;
                    var isExact = matchedOn switch
                    {
                        MatchName => row.NormalizedFullName == name,
                        MatchPhone => row.NormalizedPhone == phone,
                        _ => true,
                    };
                    return new SearchItemDto(
                        SearchKinds.Tenant,
                        row.Id,
                        row.PropertyId,
                        propertyCodes.GetValueOrDefault(row.PropertyId, string.Empty),
                        row.FullName,
                        row.FullName,
                        null,
                        row.Status.ToCanonicalValue(),
                        matchedOn,
                        isExact,
                        Phone: PhoneForReader(
                            row.Phone,
                            row.NormalizedPhone,
                            row.HoldsSensitive || row.IsCurrentPrimary
                        )
                    );
                }),
            ]
        );
    }

    internal static string? PhoneForReader(string? phone, string? normalized, bool full)
    {
        if (phone is null || normalized is null)
        {
            return null;
        }
        return full
            ? phone
            : new string('*', Math.Max(0, normalized.Length - 3))
                + normalized[Math.Max(0, normalized.Length - 3)..];
    }
}
