using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Auditing;

/// <summary>Contract audit holds ids and field names, never terms, amounts or participant data.</summary>
public sealed class ContractAuditDefinitions : IAuditDefinitionProvider
{
    /// <summary>Comma-separated names from <see cref="ContractTermsAuditSnapshot.FieldNames"/>.</summary>
    public static AuditField<string?> ChangedFields { get; } =
        new(
            "ChangedFields",
            AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.ContractRead),
            value => value,
            value =>
                value is null
                || value
                    .Split(',')
                    .All(name =>
                        ContractTermsAuditSnapshot.FieldNames.Contains(name, StringComparer.Ordinal)
                    )
        );

    public static AuditOperationDefinition Create { get; } =
        new(
            AuditAction.CreateContract,
            AuditResourceType.Contract,
            [],
            requiredCapability: Capabilities.ContractManage,
            requiresProperty: true
        );

    public static AuditOperationDefinition Update { get; } =
        new(
            AuditAction.UpdateContract,
            AuditResourceType.Contract,
            [ChangedFields],
            requiredCapability: Capabilities.ContractManage,
            variableFields: true,
            requiresProperty: true
        );

    public static AuditOperationDefinition Submit { get; } =
        new(
            AuditAction.SubmitContract,
            AuditResourceType.Contract,
            [],
            requiredCapability: Capabilities.ContractManage,
            requiresProperty: true
        );

    public static AuditOperationDefinition Revise { get; } =
        new(
            AuditAction.ReviseContract,
            AuditResourceType.Contract,
            [],
            requiredCapability: Capabilities.ContractManage,
            requiresProperty: true
        );

    public static AuditOperationDefinition SaveParticipants { get; } =
        new(
            AuditAction.SaveContractParticipants,
            AuditResourceType.Contract,
            [],
            requiredCapability: Capabilities.ContractManage,
            requiresProperty: true
        );

    public IEnumerable<AuditOperationDefinition> Definitions =>
        [Create, Update, Submit, Revise, SaveParticipants];
}
