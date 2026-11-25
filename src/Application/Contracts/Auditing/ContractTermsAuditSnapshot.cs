using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Auditing;

/// <summary>The editable draft values, compared by value. Audit keeps names, never values.</summary>
internal sealed record ContractTermsAuditSnapshot(
    Guid RoomId,
    DateOnly StartDate,
    DateOnly? PlannedEndDate,
    long RentAmount,
    int? BillingDay,
    string? ChargeStartBasis,
    long? AgreedDepositAmount,
    string? TextTerms,
    string? Note
)
{
    /// <summary>The names an update may report.</summary>
    internal static IReadOnlyList<string> FieldNames { get; } =
    [
        nameof(RoomId),
        nameof(StartDate),
        nameof(PlannedEndDate),
        nameof(RentAmount),
        nameof(BillingDay),
        nameof(ChargeStartBasis),
        nameof(AgreedDepositAmount),
        nameof(TextTerms),
        nameof(Note),
    ];

    internal static ContractTermsAuditSnapshot Capture(Contract contract) =>
        new(
            contract.RoomId,
            contract.StartDate,
            contract.PlannedEndDate,
            contract.Terms.RentAmount,
            contract.Terms.BillingDay,
            contract.Terms.ChargeStartBasis,
            contract.Terms.AgreedDepositAmount,
            contract.Terms.TextTerms,
            contract.Terms.Note
        );

    /// <summary>Names of the fields that differ, in <see cref="FieldNames"/> order.</summary>
    internal IReadOnlyList<string> ChangedFieldsTo(ContractTermsAuditSnapshot after)
    {
        var changed = new List<string>();
        void Track(bool differs, string field)
        {
            if (differs)
            {
                changed.Add(field);
            }
        }
        Track(RoomId != after.RoomId, nameof(RoomId));
        Track(StartDate != after.StartDate, nameof(StartDate));
        Track(PlannedEndDate != after.PlannedEndDate, nameof(PlannedEndDate));
        Track(RentAmount != after.RentAmount, nameof(RentAmount));
        Track(BillingDay != after.BillingDay, nameof(BillingDay));
        Track(ChargeStartBasis != after.ChargeStartBasis, nameof(ChargeStartBasis));
        Track(AgreedDepositAmount != after.AgreedDepositAmount, nameof(AgreedDepositAmount));
        Track(TextTerms != after.TextTerms, nameof(TextTerms));
        Track(Note != after.Note, nameof(Note));

        return changed;
    }
}
