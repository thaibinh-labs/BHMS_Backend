using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Auditing;

/// <summary>Contract audit holds ids and field names, never terms, amounts or participant data.</summary>
public sealed class ContractAuditDefinitions : IAuditDefinitionProvider
{
    private static readonly AuditVisibilityRequirement s_read =
        AuditVisibilityRequirement.OwnerOrAnyCapability(Capabilities.ContractRead);

    private static readonly AuditReason s_manageReason = AuditReason.Required(
        AuditVisibilityRequirement.OwnerOrAnyCapability(
            Capabilities.ContractManage,
            Capabilities.ContractRead
        )
    );

    /// <summary>Comma-separated names from <see cref="ContractTermsAuditSnapshot.FieldNames"/>.</summary>
    public static AuditField<string?> ChangedFields { get; } =
        AuditField.NameList("ChangedFields", s_read, ContractTermsAuditSnapshot.FieldNames);

    /// <summary>How the money came in: cash or bank transfer. Never the amount or the reference.</summary>
    public static AuditField<string?> DepositMethodField { get; } =
        AuditField.Text("Method", s_read, DepositMethod.All);

    /// <summary>Where the Room goes after closure: available or inactive.</summary>
    public static AuditField<string?> RoomTarget { get; } =
        new(
            "RoomTarget",
            s_read,
            value => value,
            value => value is null || Contract.IsValidRoomTarget(value)
        );

    public IEnumerable<AuditOperationDefinition> Definitions { get; } =
    [
        new(AuditAction.CreateContract, AuditResourceType.Contract, []),
        new(
            AuditAction.UpdateContract,
            AuditResourceType.Contract,
            [ChangedFields],
            variableFields: true
        ),
        new(AuditAction.SubmitContract, AuditResourceType.Contract, []),
        new(AuditAction.ReviseContract, AuditResourceType.Contract, []),
        new(AuditAction.SaveContractParticipants, AuditResourceType.Contract, []),
        new(AuditAction.RecordContractDeposit, AuditResourceType.Contract, [DepositMethodField]),
        new(
            AuditAction.VoidContractDeposit,
            AuditResourceType.Contract,
            [],
            reason: AuditReason.Required(
                AuditVisibilityRequirement.OwnerOrAnyCapability(
                    Capabilities.DepositRecord,
                    Capabilities.ContractRead
                )
            )
        ),
        new(AuditAction.ActivateContract, AuditResourceType.Contract, []),
        new(AuditAction.ConfirmContractMoveIn, AuditResourceType.Contract, []),
        new(AuditAction.CancelContract, AuditResourceType.Contract, [], reason: s_manageReason),
        new(
            AuditAction.CloseContract,
            AuditResourceType.Contract,
            [RoomTarget],
            reason: s_manageReason
        ),
        new(AuditAction.AddContractAttachment, AuditResourceType.Contract, []),
        new(AuditAction.RemoveContractAttachment, AuditResourceType.Contract, []),
    ];
}
