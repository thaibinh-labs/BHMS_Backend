using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Periods.Auditing;

/// <summary>Period and reading audit holds codes and counts, never reading values.</summary>
public sealed class BillingPeriodAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_read =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.BillingRead);

    public static AuditField<string?> Code { get; } =
        AuditField.Text("Code", AuditVisibilityRequirement.AuditReader);

    /// <summary>How many periodic readings one request saved.</summary>
    public static AuditField<int?> RecordedCount { get; } =
        AuditField.Integer("RecordedCount", s_read);

    /// <summary>How many charges a finalization stored.</summary>
    public static AuditField<int?> ChargeCount { get; } = AuditField.Integer("ChargeCount", s_read);

    /// <summary>The code of the service a usage belongs to.</summary>
    public static AuditField<string?> Service { get; } = AuditField.Text("Service", s_read);

    private static readonly AuditEntity<BillingPeriod> s_entity = AuditEntity
        .For<BillingPeriod>(AuditResourceType.BillingPeriod, period => period.Id)
        .Reference(period => period.Code)
        .Field(Code, period => period.Code);

    public IEnumerable<AuditEntity> Entities { get; } = [s_entity];

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(AuditAction.OpenBillingPeriod, AuditResourceType.BillingPeriod, [Code]),
        new(
            AuditAction.RecordPeriodicReadings,
            AuditResourceType.BillingPeriod,
            [RecordedCount],
            reference: true
        ),
        new(
            AuditAction.RecordServiceUsage,
            AuditResourceType.BillingPeriod,
            [Service],
            reference: true
        ),
        new(
            AuditAction.CorrectServiceUsage,
            AuditResourceType.BillingPeriod,
            [Service],
            reason: AuditReason.Required(s_read),
            reference: true
        ),
        new(
            AuditAction.FinalizeBillingPeriod,
            AuditResourceType.BillingPeriod,
            [ChargeCount],
            reference: true
        ),
        new(
            AuditAction.FinalizeContractCharges,
            AuditResourceType.BillingPeriod,
            [ChargeCount],
            reference: true
        ),
        new(
            AuditAction.CorrectMeterReading,
            AuditResourceType.Meter,
            [],
            reason: AuditReason.Required(s_read)
        ),
    ];
}
