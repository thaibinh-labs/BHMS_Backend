using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Invoices.Auditing;

/// <summary>Invoice audit holds codes, months and totals; descriptions and recipients stay out.</summary>
public sealed class InvoiceAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_read =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.InvoiceRead);

    public static AuditField<string?> Month { get; } = AuditField.Text("Month", s_read);

    public static AuditField<string?> Code { get; } = AuditField.Text("Code", s_read);

    public static AuditField<string?> Total { get; } = AuditField.Text("Total", s_read);

    /// <summary>How many drafts one request created.</summary>
    public static AuditField<int?> DraftCount { get; } = AuditField.Integer("DraftCount", s_read);

    public IEnumerable<AuditEntity> Entities { get; } = [];

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(
            AuditAction.GenerateInvoiceDrafts,
            AuditResourceType.Property,
            [Month, DraftCount],
            reference: true
        ),
        new(AuditAction.SaveInvoiceDraft, AuditResourceType.Invoice, [Total], reference: true),
        new(AuditAction.IssueInvoice, AuditResourceType.Invoice, [Code, Total], reference: true),
        new(AuditAction.CreateSettlementInvoice, AuditResourceType.Contract, [], reference: true),
        new(
            AuditAction.AdjustInvoice,
            AuditResourceType.Invoice,
            [Total],
            reason: AuditReason.Required(s_read),
            reference: true
        ),
        new(
            AuditAction.CancelIssuedInvoice,
            AuditResourceType.Invoice,
            [],
            reason: AuditReason.Required(s_read),
            reference: true
        ),
        new(
            AuditAction.CancelInvoiceDraft,
            AuditResourceType.Invoice,
            [],
            reason: AuditReason.Required(s_read),
            reference: true
        ),
    ];
}
