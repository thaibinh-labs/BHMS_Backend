using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Meters.Auditing;

/// <summary>Meter audit holds the code, kind, utility and status; never reading values.</summary>
public sealed class MeterAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_read =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.BillingRead);

    private static readonly AuditReason s_reason = AuditReason.Required(s_read);

    private static readonly string[] s_detailFields =
    [
        nameof(Meter.Code),
        nameof(Meter.Serial),
        nameof(Meter.Note),
    ];

    public static AuditField<string?> Code { get; } =
        AuditField.Text("Code", AuditVisibilityRequirement.AuditReader);

    public static AuditField<string?> Utility { get; } =
        AuditField.Text("Utility", s_read, UtilityTypeValues.All);

    public static AuditField<string?> Kind { get; } =
        AuditField.Text("Kind", s_read, MeterKindValues.All);

    public static AuditField<string?> Status { get; } =
        AuditField.Canonical<MeterStatus>(
            "Status",
            AuditVisibilityRequirement.AuditReader,
            MeterValueExtensions.TryParseStatus
        );

    /// <summary>Comma-separated names of the changed details, never the values.</summary>
    public static AuditField<string?> ChangedFields { get; } =
        AuditField.NameList("ChangedFields", s_read, s_detailFields);

    private static readonly AuditEntity<Meter> s_entity = AuditEntity
        .For<Meter>(AuditResourceType.Meter, meter => meter.Id)
        .Reference(meter => meter.Code?.Value)
        .Field(Code, meter => meter.Code?.Value)
        .Field(Utility, meter => meter.Utility.ToCanonicalValue())
        .Field(Kind, meter => meter.Kind.ToCanonicalValue())
        .Field(Status, meter => meter.Status.ToCanonicalValue())
        .Names(
            ChangedFields,
            (nameof(Meter.Code), meter => meter.Code?.Value),
            (nameof(Meter.Serial), meter => meter.Serial),
            (nameof(Meter.Note), meter => meter.Note)
        );

    public IEnumerable<AuditEntity> Entities { get; } = [s_entity];

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(AuditAction.CreateMeter, AuditResourceType.Meter, [Code, Utility, Kind]),
        new(
            AuditAction.UpdateMeter,
            AuditResourceType.Meter,
            [ChangedFields],
            variableFields: true
        ),
        new(
            AuditAction.SetMeterStatus,
            AuditResourceType.Meter,
            [Status],
            reason: s_reason,
            reference: true
        ),
        new(
            AuditAction.ReplaceMeter,
            AuditResourceType.Meter,
            [Status],
            reason: s_reason,
            reference: true
        ),
    ];
}
