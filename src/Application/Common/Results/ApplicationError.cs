using System.Collections.Frozen;

namespace BHMS_Backend.Application.Common.Results;

/// <summary>
/// An expected rejection. Messages and field errors must be deliberately safe for the caller.
/// Audit metadata is internal and is never a public API error code.
/// </summary>
public sealed class ApplicationError
{
    public ApplicationError(
        ApplicationErrorKind kind,
        string? safeMessage = null,
        IReadOnlyDictionary<string, string[]>? fieldErrors = null,
        string? currentVersion = null,
        string? denialReasonCode = null
    )
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (safeMessage is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(safeMessage);
        }

        if (fieldErrors is not null && kind != ApplicationErrorKind.Validation)
        {
            throw new ArgumentException(
                "Field errors require a validation rejection.",
                nameof(fieldErrors)
            );
        }

        if (currentVersion is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);
            if (kind != ApplicationErrorKind.Concurrency)
            {
                throw new ArgumentException(
                    "A current version requires a concurrency rejection.",
                    nameof(currentVersion)
                );
            }
        }

        if (denialReasonCode is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(denialReasonCode);
        }

        var errors = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        if (fieldErrors is not null)
        {
            foreach (var (field, messages) in fieldErrors)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(field);
                ArgumentNullException.ThrowIfNull(messages);
                foreach (var message in messages)
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(message);
                }

                errors.Add(field, Array.AsReadOnly(messages.ToArray()));
            }
        }

        Kind = kind;
        SafeMessage = safeMessage;
        FieldErrors = errors.ToFrozenDictionary(StringComparer.Ordinal);
        CurrentVersion = currentVersion;
        DenialReasonCode = denialReasonCode;
    }

    public ApplicationErrorKind Kind { get; }
    public string? SafeMessage { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> FieldErrors { get; }
    public string? CurrentVersion { get; }
    public string? DenialReasonCode { get; }
}
