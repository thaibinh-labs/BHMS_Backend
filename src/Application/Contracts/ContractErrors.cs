using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Contracts.Messages;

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

    internal static ApplicationError SubmitIncomplete(IEnumerable<string> missingFields) =>
        ApplicationErrors.Validation(
            missingFields.ToDictionary(
                field => field,
                _ => new[] { ContractMessages.SubmitIncomplete }
            ),
            AuditReasonCode.ContractSubmitIncomplete
        );
}
