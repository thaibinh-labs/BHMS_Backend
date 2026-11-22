using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;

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

    /// <summary>How the money came in: cash or bank transfer. Never the amount or the reference.</summary>
    public static AuditField<string?> DepositMethodField { get; } =
        new(
            "Method",
            AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.ContractRead),
            value => value,
            value => value is null || DepositMethod.IsValid(value),
            DepositMethod.All
        );

    public static AuditOperationDefinition RecordDeposit { get; } =
        new(
            AuditAction.RecordContractDeposit,
            AuditResourceType.Contract,
            [DepositMethodField],
            requiredCapability: Capabilities.DepositRecord,
            requiresProperty: true
        );

    public static AuditOperationDefinition VoidDeposit { get; } =
        new(
            AuditAction.VoidContractDeposit,
            AuditResourceType.Contract,
            [],
            businessReason: AuditVisibilityRequirement.OwnerOrAnyCapability(
                Capabilities.DepositRecord,
                Capabilities.ContractRead
            ),
            requiredCapability: Capabilities.DepositRecord,
            requiresReason: true,
            requiresProperty: true
        );

    public static AuditOperationDefinition Activate { get; } =
        new(
            AuditAction.ActivateContract,
            AuditResourceType.Contract,
            [],
            requiredCapability: Capabilities.ContractManage,
            requiresProperty: true
        );

    public static AuditOperationDefinition ConfirmMoveIn { get; } =
        new(
            AuditAction.ConfirmContractMoveIn,
            AuditResourceType.Contract,
            [],
            requiredCapability: Capabilities.ContractManage,
            requiresProperty: true
        );

    /// <summary>Where the Room goes after closure: available or inactive.</summary>
    public static AuditField<string?> RoomTarget { get; } =
        new(
            "RoomTarget",
            AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.ContractRead),
            value => value,
            value => value is null || ContractRoomTarget.IsValid(value),
            ContractRoomTarget.All
        );

    public static AuditOperationDefinition Cancel { get; } =
        new(
            AuditAction.CancelContract,
            AuditResourceType.Contract,
            [],
            businessReason: AuditVisibilityRequirement.OwnerOrAnyCapability(
                Capabilities.ContractManage,
                Capabilities.ContractRead
            ),
            requiredCapability: Capabilities.ContractManage,
            requiresReason: true,
            requiresProperty: true
        );

    public static AuditOperationDefinition Close { get; } =
        new(
            AuditAction.CloseContract,
            AuditResourceType.Contract,
            [RoomTarget],
            businessReason: AuditVisibilityRequirement.OwnerOrAnyCapability(
                Capabilities.ContractManage,
                Capabilities.ContractRead
            ),
            requiredCapability: Capabilities.ContractManage,
            requiresReason: true,
            requiresProperty: true
        );

    public static AuditOperationDefinition AddAttachment { get; } =
        new(
            AuditAction.AddContractAttachment,
            AuditResourceType.Contract,
            [],
            requiredCapability: Capabilities.ContractManage,
            requiresProperty: true
        );

    public static AuditOperationDefinition RemoveAttachment { get; } =
        new(
            AuditAction.RemoveContractAttachment,
            AuditResourceType.Contract,
            [],
            requiredCapability: Capabilities.ContractManage,
            requiresProperty: true
        );

    public IEnumerable<AuditOperationDefinition> Definitions =>
        [
            Create,
            Update,
            Submit,
            Revise,
            SaveParticipants,
            RecordDeposit,
            VoidDeposit,
            Activate,
            ConfirmMoveIn,
            Cancel,
            Close,
            AddAttachment,
            RemoveAttachment,
        ];
}
