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

    private static readonly string[] s_termFields =
    [
        nameof(Contract.RoomId),
        nameof(Contract.StartDate),
        nameof(Contract.PlannedEndDate),
        nameof(ContractTerms.RentAmount),
        nameof(ContractTerms.BillingDay),
        nameof(ContractTerms.ChargeStartBasis),
        nameof(ContractTerms.AgreedDepositAmount),
        nameof(ContractTerms.TextTerms),
        nameof(ContractTerms.Note),
    ];

    /// <summary>Comma-separated names of the changed draft values, never the values.</summary>
    public static AuditField<string?> ChangedFields { get; } =
        AuditField.NameList("ChangedFields", s_read, s_termFields);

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

    private static readonly AuditEntity<Contract> s_entity = AuditEntity
        .For<Contract>(AuditResourceType.Contract, contract => contract.Id)
        .Names(
            ChangedFields,
            (nameof(Contract.RoomId), contract => contract.RoomId),
            (nameof(Contract.StartDate), contract => contract.StartDate),
            (nameof(Contract.PlannedEndDate), contract => contract.PlannedEndDate),
            (nameof(ContractTerms.RentAmount), contract => contract.Terms?.RentAmount),
            (nameof(ContractTerms.BillingDay), contract => contract.Terms?.BillingDay),
            (nameof(ContractTerms.ChargeStartBasis), contract => contract.Terms?.ChargeStartBasis),
            (
                nameof(ContractTerms.AgreedDepositAmount),
                contract => contract.Terms?.AgreedDepositAmount
            ),
            (nameof(ContractTerms.TextTerms), contract => contract.Terms?.TextTerms),
            (nameof(ContractTerms.Note), contract => contract.Terms?.Note)
        );

    public IEnumerable<AuditEntity> Entities { get; } = [s_entity];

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
