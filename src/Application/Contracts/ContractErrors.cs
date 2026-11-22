using BHMS_Backend.Application.Common.Auditing;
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

    internal static ApplicationError SubmitIncomplete(IEnumerable<string> missingFields) =>
        ApplicationErrors.Validation(
            missingFields.ToDictionary(
                field => field,
                _ => new[] { ContractMessages.SubmitIncomplete }
            ),
            AuditReasonCode.ContractSubmitIncomplete
        );
}
