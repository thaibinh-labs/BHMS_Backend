using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Payments.Auditing;

/// <summary>Payment audit holds the code, the amount and the method; references and notes stay out.</summary>
public sealed class PaymentAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_read =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.PaymentRecord);

    public static AuditField<string?> Code { get; } = AuditField.Text("Code", s_read);

    public static AuditField<string?> Amount { get; } = AuditField.Text("Amount", s_read);

    public static AuditField<string?> Method { get; } = AuditField.Text("Method", s_read);

    public IEnumerable<AuditEntity> Entities { get; } = [];

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(
            AuditAction.RecordPayment,
            AuditResourceType.Payment,
            [Code, Amount, Method],
            reference: true
        ),
        new(AuditAction.AllocatePayment, AuditResourceType.Payment, [Amount], reference: true),
        new(
            AuditAction.ReversePaymentAllocation,
            AuditResourceType.Payment,
            [Amount],
            reason: AuditReason.Required(s_read),
            reference: true
        ),
        new(
            AuditAction.VoidPayment,
            AuditResourceType.Payment,
            [Amount],
            reason: AuditReason.Required(s_read),
            reference: true
        ),
        new(
            AuditAction.RefundPayment,
            AuditResourceType.Payment,
            [Amount],
            reason: AuditReason.Required(s_read),
            reference: true
        ),
    ];
}
