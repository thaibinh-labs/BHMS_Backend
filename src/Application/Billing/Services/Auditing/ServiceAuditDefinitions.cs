using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services.Auditing;

/// <summary>
/// Every service, series and version change is recorded on its service. Prices are business
/// settings, not personal data, so a version change records its month, method and prices.
/// </summary>
public sealed class ServiceAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_read =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.BillingRead);

    public static AuditField<string?> Code { get; } =
        AuditField.Text("Code", AuditVisibilityRequirement.AuditReader);

    public static AuditField<string?> Category { get; } =
        AuditField.Text("Category", s_read, ServiceValues.Categories);

    public static AuditField<string?> Name { get; } = AuditField.Text("Name", s_read);

    public static AuditField<string?> Series { get; } = AuditField.Text("Series", s_read);

    public static AuditField<string?> StartMonth { get; } = AuditField.Text("StartMonth", s_read);

    public static AuditField<string?> Method { get; } =
        AuditField.Text("Method", s_read, ServiceValues.Methods);

    public static AuditField<string?> Price { get; } = AuditField.Text("Price", s_read);

    public static AuditField<string?> Choice { get; } =
        AuditField.Text("Choice", s_read, ContractServiceAssignment.Choices);

    private static readonly AuditEntity<ServiceDefinition> s_entity = AuditEntity
        .For<ServiceDefinition>(AuditResourceType.Service, service => service.Id)
        .Reference(service => service.Code?.Value)
        .Field(Code, service => service.Code?.Value)
        .Field(Category, service => service.Category.ToCanonicalValue())
        .Field(Name, service => service.Name);

    public IEnumerable<AuditEntity> Entities { get; } = [s_entity];

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(
            AuditAction.CreateService,
            AuditResourceType.Service,
            [Code, Category, Series, StartMonth, Method, Price],
            variableFields: true
        ),
        new(AuditAction.UpdateService, AuditResourceType.Service, [Name]),
        new(AuditAction.CreatePolicySeries, AuditResourceType.Service, [Series]),
        new(AuditAction.UpdatePolicySeries, AuditResourceType.Service, [Series]),
        new(AuditAction.SetDefaultPolicySeries, AuditResourceType.Service, [Series]),
        new(
            AuditAction.CreatePolicyVersion,
            AuditResourceType.Service,
            [Series, StartMonth, Method, Price],
            variableFields: true
        ),
        new(
            AuditAction.UpdatePolicyVersion,
            AuditResourceType.Service,
            [Series, StartMonth, Method, Price],
            reason: AuditReason.Optional(s_read),
            variableFields: true
        ),
        new(AuditAction.PublishPolicyVersion, AuditResourceType.Service, [Series, StartMonth]),
        new(
            AuditAction.CancelPolicyVersion,
            AuditResourceType.Service,
            [Series, StartMonth],
            reason: AuditReason.Required(s_read)
        ),
        new(
            AuditAction.AssignContractService,
            AuditResourceType.Contract,
            [Code, StartMonth, Choice],
            reason: AuditReason.Required(s_read)
        ),
    ];

    /// <summary>The values a version change records, after it changed.</summary>
    internal static IEnumerable<AuditFieldChange> VersionChanges(
        ServicePolicySeries series,
        ServicePolicyVersion version,
        bool withPrice
    )
    {
        yield return Series.Change(null, series.Name);
        yield return StartMonth.Change(null, ServicePolicyVersion.MonthCode(version.StartMonth));
        if (withPrice)
        {
            yield return Method.Change(null, version.Method.ToCanonicalValue());
            if ((version.UnitPrice ?? version.FixedAmount) is { } price)
            {
                yield return Price.Change(
                    null,
                    price.ToString(System.Globalization.CultureInfo.InvariantCulture)
                );
            }
        }
    }
}
