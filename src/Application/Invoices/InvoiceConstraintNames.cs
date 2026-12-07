using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Invoices;

public static class InvoiceConstraintNames
{
    public const string MonthUnique = "UX_Invoices_ContractId_Month_Active";
    public const string SettlementUnique = "UX_Invoices_ContractId_Settlement_Active";
    public const string CodeUnique = "UX_Invoices_PropertyId_CodeSequence";
    public const string SourceUnique = "UX_InvoiceLines_SourceKey_Active";

    internal static IReadOnlyDictionary<string, Func<ApplicationError>> Errors { get; } =
        new Dictionary<string, Func<ApplicationError>>
        {
            [MonthUnique] = InvoiceErrors.SourceTaken,
            [SettlementUnique] = InvoiceErrors.SourceTaken,
            [SourceUnique] = InvoiceErrors.SourceTaken,
            [CodeUnique] = InvoiceErrors.Concurrency,
        };
}
