using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Domain.Contracts;

public enum DepositStatus
{
    Collected,
    Held,
    Voided,
}

public static class DepositStatusValues
{
    public const string Collected = "collected";
    public const string Held = "held";
    public const string Voided = "voided";
}

public static class DepositStatusExtensions
{
    public static string ToCanonicalValue(this DepositStatus status) =>
        status switch
        {
            DepositStatus.Collected => DepositStatusValues.Collected,
            DepositStatus.Held => DepositStatusValues.Held,
            DepositStatus.Voided => DepositStatusValues.Voided,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static DepositStatus FromCanonicalValue(string value) =>
        value switch
        {
            DepositStatusValues.Collected => DepositStatus.Collected,
            DepositStatusValues.Held => DepositStatus.Held,
            DepositStatusValues.Voided => DepositStatus.Voided,
            _ => throw new ArgumentException("Unknown Deposit status.", nameof(value)),
        };

    public static bool TryFromCanonicalValue(string? value, out DepositStatus status)
    {
        switch (value)
        {
            case DepositStatusValues.Collected:
                status = DepositStatus.Collected;
                return true;
            case DepositStatusValues.Held:
                status = DepositStatus.Held;
                return true;
            case DepositStatusValues.Voided:
                status = DepositStatus.Voided;
                return true;
            default:
                status = default;
                return false;
        }
    }
}

public static class DepositMethod
{
    public const string Cash = "cash";
    public const string BankTransfer = "bank_transfer";

    public static IReadOnlyList<string> All { get; } = [Cash, BankTransfer];

    public static bool IsValid(string? value) => value is Cash or BankTransfer;
}

/// <summary>
/// The money actually collected as a Contract deposit. It belongs to the Contract, is not a
/// Payment, is never revenue and never offsets a Debt. It moves
/// <c>collected</c> to <c>held</c> at activation, or <c>collected</c> to <c>voided</c> before it.
/// </summary>
public sealed class ContractDeposit : BaseAuditableEntity
{
    public const int ReferenceMaxLength = 200;
    public const int VoidReasonMaxLength = 500;

    private ContractDeposit() { }

    public Guid ContractId { get; private set; }
    public long Amount { get; private set; }
    public DateOnly CollectedOn { get; private set; }
    public string Method { get; private set; } = string.Empty;

    /// <summary>The bank transaction reference, or an optional receipt number for cash.</summary>
    public string? Reference { get; private set; }

    public DepositStatus Status { get; private set; }
    public string? VoidReason { get; private set; }
    public DateTimeOffset? VoidedAt { get; private set; }
    public Guid? VoidedBy { get; private set; }

    public static ContractDeposit Record(
        Guid contractId,
        long amount,
        DateOnly collectedOn,
        DateOnly today,
        string method,
        string? reference
    )
    {
        if (contractId == Guid.Empty)
        {
            throw new ArgumentException("A Contract is required.", nameof(contractId));
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(amount, 1);
        _ = Money.Create(amount);
        if (!DateRules.IsNotInFuture(collectedOn, today))
        {
            throw new ArgumentException(
                "The collection date cannot be in the future.",
                nameof(collectedOn)
            );
        }
        if (!DepositMethod.IsValid(method))
        {
            throw new ArgumentException("A valid method is required.", nameof(method));
        }
        reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (method == DepositMethod.BankTransfer && reference is null)
        {
            throw new ArgumentException(
                "A bank transfer needs its transaction reference.",
                nameof(reference)
            );
        }
        if (!TextRules.FitsAfterTrimming(reference, ReferenceMaxLength))
        {
            throw new ArgumentException("The reference is too long.", nameof(reference));
        }
        return new ContractDeposit
        {
            ContractId = contractId,
            Amount = amount,
            CollectedOn = collectedOn,
            Method = method,
            Reference = reference,
            Status = DepositStatus.Collected,
        };
    }

    /// <summary>Cancels a collected deposit that was recorded wrongly, with a reason.</summary>
    public LifecycleTransitionOutcome Void(string reason, Guid actorId, DateTimeOffset now)
    {
        if (!IsValidVoidReason(reason))
        {
            throw new ArgumentException("A meaningful reason is required.", nameof(reason));
        }
        if (Status != DepositStatus.Collected)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = DepositStatus.Voided;
        VoidReason = reason.Trim();
        VoidedAt = now;
        VoidedBy = actorId;
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    /// <summary>Activation keeps the deposit: it is held until a later settlement.</summary>
    public LifecycleTransitionOutcome Hold(DateTimeOffset now)
    {
        if (Status != DepositStatus.Collected)
        {
            return LifecycleTransitionOutcome.InvalidCurrentState;
        }
        Status = DepositStatus.Held;
        LastModified = now;
        return LifecycleTransitionOutcome.Succeeded;
    }

    public static bool IsValidVoidReason(string? reason) =>
        TextRules.IsRequired(reason, VoidReasonMaxLength);
}
