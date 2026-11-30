using BHMS_Backend.Application.Billing.Messages;
using BHMS_Backend.Application.Billing.Readings;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Contracts.Messages;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts;

internal static class ContractErrors
{
    internal static ApplicationError Lifecycle() =>
        ApplicationErrors.Lifecycle(
            ContractMessages.ContractLifecycleConflict,
            AuditReasonCode.ContractLifecycleConflict
        );

    internal static ApplicationError RoomInactive() =>
        ApplicationErrors.Lifecycle(
            ContractMessages.RoomInactive,
            AuditReasonCode.ContractRoomInactive
        );

    /// <summary>Identical for a missing, inactive, unlinked or unreachable Tenant.</summary>
    internal static ApplicationError HolderNotEligible() =>
        ApplicationErrors.Validation(
            ContractFields.PrimaryContractHolder,
            ContractMessages.HolderNotEligible,
            AuditReasonCode.ContractHolderNotEligible
        );

    /// <summary>The same answer for a missing, inactive, unlinked or unreachable Tenant.</summary>
    internal static ApplicationError ParticipantNotEligible(string field) =>
        ApplicationErrors.Validation(
            field,
            ContractMessages.ParticipantNotEligible,
            AuditReasonCode.ContractParticipantNotEligible
        );

    internal static ApplicationError CapacityExceeded(int capacity) =>
        ApplicationErrors.Validation(
            ContractFields.Occupants,
            MessageText.Format(ContractMessages.CapacityExceeded, capacity),
            AuditReasonCode.ContractCapacityExceeded
        );

    internal static ApplicationError OccupantStartBeforeContract() =>
        ApplicationErrors.Validation(
            ContractFields.Occupants,
            ContractMessages.OccupantStartBeforeContract
        );

    /// <summary>Names the conflicting Contract only when it is at the same Property.</summary>
    internal static ApplicationError StayOverlap(string? conflictingCode) =>
        ApplicationErrors.Lifecycle(
            conflictingCode is null
                ? ContractMessages.StayOverlapElsewhere
                : MessageText.Format(ContractMessages.StayOverlap, conflictingCode),
            AuditReasonCode.ContractStayOverlap
        );

    internal static ApplicationError DepositNotRequired() =>
        ApplicationErrors.Lifecycle(
            ContractMessages.DepositNotRequired,
            AuditReasonCode.ContractDepositNotRequired
        );

    internal static ApplicationError DepositAmountMismatch(long agreed) =>
        ApplicationErrors.Validation(
            ContractFields.DepositAmount,
            MessageText.Format(ContractMessages.DepositAmountMismatch, agreed),
            AuditReasonCode.ContractDepositAmountMismatch
        );

    /// <summary>One live deposit per Contract; the unique index decides a race.</summary>
    internal static ApplicationError DepositExists() =>
        ApplicationErrors.Duplicate(
            ContractMessages.DepositExists,
            AuditReasonCode.ContractDepositExists
        );

    /// <summary>Names each locked field, so the client can mark them.</summary>
    internal static ApplicationError FieldsLocked(IEnumerable<string> fields) =>
        ApplicationErrors.Validation(
            fields.ToDictionary(field => field, _ => new[] { ContractMessages.FieldLocked }),
            AuditReasonCode.ContractFieldLocked
        );

    internal static ApplicationError FileEmpty() =>
        ApplicationErrors.Validation(ContractFields.File, ContractMessages.FileEmpty);

    internal static ApplicationError FileTooLarge() =>
        ApplicationErrors.Validation(ContractFields.File, ContractMessages.FileTooLarge);

    internal static ApplicationError FileTypeNotSupported() =>
        ApplicationErrors.Validation(ContractFields.File, ContractMessages.FileTypeNotSupported);

    internal static ApplicationError TooManyFiles() =>
        ApplicationErrors.Lifecycle(
            MessageText.Format(ContractMessages.TooManyFiles, ContractAttachment.MaxPerContract),
            AuditReasonCode.ContractTooManyFiles
        );

    /// <summary>The Room is held by another Contract or is inactive; one answer for both.</summary>
    internal static ApplicationError RoomNotAvailable() =>
        ApplicationErrors.Lifecycle(
            ContractMessages.RoomNotAvailable,
            AuditReasonCode.ContractRoomNotAvailable
        );

    internal static ApplicationError DepositRequired() =>
        ApplicationErrors.Lifecycle(
            ContractMessages.DepositRequired,
            AuditReasonCode.ContractDepositRequired
        );

    internal static ApplicationError NoOccupants() =>
        ApplicationErrors.Validation(
            ContractFields.Occupants,
            ContractMessages.NoOccupants,
            AuditReasonCode.ContractNoOccupants
        );

    internal static ApplicationError SignedDateInvalid() =>
        ApplicationErrors.Validation(ContractFields.SignedOn, ContractMessages.SignedDateInvalid);

    internal static ApplicationError MoveInDateInvalid() =>
        ApplicationErrors.Validation(ContractFields.MoveInDate, ContractMessages.MoveInDateInvalid);

    internal static ApplicationError CancelBlockedByDeposit() =>
        ApplicationErrors.Lifecycle(
            ContractMessages.CancelBlockedByDeposit,
            AuditReasonCode.ContractCancelBlockedByDeposit
        );

    internal static ApplicationError EndDateInvalid() =>
        ApplicationErrors.Validation(ContractFields.ActualEndDate, ContractMessages.EndDateInvalid);

    internal static ApplicationError RoomTargetInvalid() =>
        ApplicationErrors.Validation(ContractFields.RoomTarget, ContractMessages.RoomTargetInvalid);

    /// <summary>Readings were sent for a step that records none.</summary>
    internal static ApplicationError ReadingsNotExpected() =>
        ApplicationErrors.Validation(
            HandoverReadings.Field,
            MessageText.Format(BillingMessages.HandoverReadingsMismatch, "-")
        );

    internal static ApplicationError SubmitIncomplete(IEnumerable<string> missingFields) =>
        ApplicationErrors.Validation(
            missingFields.ToDictionary(
                field => field,
                _ => new[] { ContractMessages.SubmitIncomplete }
            ),
            AuditReasonCode.ContractSubmitIncomplete
        );
}
