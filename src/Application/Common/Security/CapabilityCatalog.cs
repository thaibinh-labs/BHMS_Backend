using BHMS_Backend.Domain.Constants;

namespace BHMS_Backend.Application.Common.Security;

public enum CapabilityRisk
{
    Standard,
    Sensitive,
    High,
    Critical,
}

public sealed record CapabilityDefinition(
    string Key,
    string Module,
    string Action,
    CapabilityRisk Risk
);

public static class CapabilityCatalog
{
    public static IReadOnlyList<CapabilityDefinition> All { get; } =
    [
        new(Capabilities.PropertyCreate, "property", "create", CapabilityRisk.High),
        new(Capabilities.PropertyRead, "property", "read", CapabilityRisk.Standard),
        new(Capabilities.PropertyManage, "property", "manage", CapabilityRisk.High),
        new(Capabilities.TenantRead, "tenant", "read", CapabilityRisk.Sensitive),
        new(Capabilities.TenantManage, "tenant", "manage", CapabilityRisk.High),
        new(Capabilities.TenantSensitiveRead, "tenant", "sensitive.read", CapabilityRisk.Sensitive),
        new(Capabilities.ContractRead, "contract", "read", CapabilityRisk.Sensitive),
        new(Capabilities.ContractManage, "contract", "manage", CapabilityRisk.High),
        new(Capabilities.DepositRecord, "deposit", "record", CapabilityRisk.High),
        new(Capabilities.BillingRead, "billing", "read", CapabilityRisk.Standard),
        new(Capabilities.BillingManage, "billing", "manage", CapabilityRisk.High),
        new(Capabilities.InvoiceRead, "invoice", "read", CapabilityRisk.Sensitive),
        new(Capabilities.InvoiceManage, "invoice", "manage", CapabilityRisk.High),
        new(Capabilities.InvoiceCorrect, "invoice", "correct", CapabilityRisk.Critical),
        new(Capabilities.PaymentRecord, "payment", "record", CapabilityRisk.High),
        new(Capabilities.PaymentCorrect, "payment", "correct", CapabilityRisk.Critical),
        new(Capabilities.AccessUsersManage, "access", "users.manage", CapabilityRisk.Critical),
        new(Capabilities.AccessRolesManage, "access", "roles.manage", CapabilityRisk.Critical),
        new(Capabilities.AuditRead, "audit", "read", CapabilityRisk.Sensitive),
        new(
            Capabilities.ReportOperationalRead,
            "report",
            "operational.read",
            CapabilityRisk.Standard
        ),
        new(Capabilities.ReportFinancialRead, "report", "financial.read", CapabilityRisk.Sensitive),
    ];

    public static IReadOnlySet<string> KnownKeys { get; } =
        All.Select(definition => definition.Key).ToHashSet(StringComparer.Ordinal);

    public static IReadOnlySet<string> CriticalOwnerKeys { get; } =
        new HashSet<string>(
            [Capabilities.AccessUsersManage, Capabilities.AccessRolesManage],
            StringComparer.Ordinal
        );

    public static IReadOnlyDictionary<string, IReadOnlySet<string>> DefaultRoleMappings { get; } =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            [Roles.Owner] = new HashSet<string>(KnownKeys, StringComparer.Ordinal),
            [Roles.Manager] = new HashSet<string>(
                [
                    Capabilities.PropertyRead,
                    Capabilities.PropertyManage,
                    Capabilities.TenantRead,
                    Capabilities.TenantManage,
                    Capabilities.TenantSensitiveRead,
                    Capabilities.ContractRead,
                    Capabilities.ContractManage,
                    Capabilities.DepositRecord,
                    Capabilities.BillingRead,
                    Capabilities.BillingManage,
                    Capabilities.InvoiceRead,
                    Capabilities.InvoiceManage,
                    Capabilities.PaymentRecord,
                    Capabilities.AuditRead,
                    Capabilities.ReportOperationalRead,
                    Capabilities.ReportFinancialRead,
                ],
                StringComparer.Ordinal
            ),
            [Roles.CashierAccountant] = new HashSet<string>(
                [
                    Capabilities.PropertyRead,
                    Capabilities.TenantRead,
                    Capabilities.ContractRead,
                    Capabilities.DepositRecord,
                    Capabilities.BillingRead,
                    Capabilities.InvoiceRead,
                    Capabilities.PaymentRecord,
                    Capabilities.ReportFinancialRead,
                ],
                StringComparer.Ordinal
            ),
        };

    /// <summary>Capabilities no staff role can hold, including access administration.</summary>
    public static IReadOnlySet<string> OwnerOnlyKeys { get; } =
        new HashSet<string>(
            [
                Capabilities.PropertyCreate,
                Capabilities.InvoiceCorrect,
                Capabilities.PaymentCorrect,
                Capabilities.AccessUsersManage,
                Capabilities.AccessRolesManage,
            ],
            StringComparer.Ordinal
        );

    public static bool IsPropertyEligible(string key) =>
        IsKnown(key) && !OwnerOnlyKeys.Contains(key);

    public static bool IsKnown(string capability) => KnownKeys.Contains(capability);
}
