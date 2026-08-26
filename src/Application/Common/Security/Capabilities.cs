namespace BHMS_Backend.Application.Common.Security;

public static class Capabilities
{
    public const string PropertyCreate = "property.create";
    public const string PropertyRead = "property.read";
    public const string PropertyManage = "property.manage";
    public const string TenantRead = "tenant.read";
    public const string TenantManage = "tenant.manage";
    public const string TenantSensitiveRead = "tenant.sensitive.read";
    public const string ContractRead = "contract.read";
    public const string ContractManage = "contract.manage";
    public const string DepositRecord = "deposit.record";
    public const string BillingRead = "billing.read";
    public const string BillingManage = "billing.manage";
    public const string InvoiceRead = "invoice.read";
    public const string InvoiceManage = "invoice.manage";
    public const string InvoiceCorrect = "invoice.correct";
    public const string PaymentRecord = "payment.record";
    public const string PaymentCorrect = "payment.correct";
    public const string AccessUsersManage = "access.users.manage";
    public const string AccessRolesManage = "access.roles.manage";
    public const string AuditRead = "audit.read";
    public const string ReportOperationalRead = "report.operational.read";
    public const string ReportFinancialRead = "report.financial.read";
}
