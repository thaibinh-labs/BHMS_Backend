using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Reports.Search;

/// <summary>The kinds of resource a search can return, each read with its own capability.</summary>
public static class SearchKinds
{
    public const string Room = "room";
    public const string Tenant = "tenant";
    public const string Contract = "contract";
    public const string Invoice = "invoice";
    public const string Debt = "debt";

    public static IReadOnlyList<string> All { get; } = [Room, Tenant, Contract, Invoice, Debt];

    /// <summary>Rooms are operational data; Contract, Invoice and Debt are financial context.</summary>
    internal static string CapabilityOf(string kind) =>
        kind switch
        {
            Room => Capabilities.ReportOperationalRead,
            Tenant => Capabilities.TenantRead,
            Contract => Capabilities.ContractRead,
            _ => Capabilities.InvoiceRead,
        };
}

public static class SearchDebtStates
{
    public const string Overdue = "overdue";
    public const string Unpaid = "unpaid";
    public const string PartiallyPaid = "partially_paid";

    public static IReadOnlyList<string> All { get; } = [Overdue, Unpaid, PartiallyPaid];
}

public static class SearchLimits
{
    public const int MinTermLength = 2;
    public const int MaxTermLength = 100;
    public const int DefaultPageSize = 10;
    public const int MaxPageSize = 25;
}

public static class SearchFields
{
    public const string Term = "term";
    public const string Kinds = "kinds";
    public const string PageSize = "pageSize";
    public const string DebtState = "debtState";
}
