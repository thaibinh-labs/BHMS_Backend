using System.Collections.Frozen;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Auditing;

public sealed class AuditReaderContext(
    bool isOwner,
    Guid? propertyId,
    IEnumerable<string> capabilities
)
{
    public bool IsOwner { get; } = isOwner;

    public Guid? PropertyId { get; } = propertyId;

    public IReadOnlySet<string> Capabilities { get; } =
        capabilities.ToFrozenSet(StringComparer.Ordinal);

    public bool HasAuditAccess =>
        IsOwner
        || PropertyId is { } id
            && id != Guid.Empty
            && Capabilities.Contains(Common.Security.Capabilities.AuditRead);
}

public sealed class AuditVisibilityRequirement
{
    private readonly bool _allowAuditReader;

    private readonly bool _allowOwner;

    private AuditVisibilityRequirement(
        bool allowAuditReader,
        bool allowOwner,
        IEnumerable<string> capabilities
    )
    {
        _allowAuditReader = allowAuditReader;
        _allowOwner = allowOwner;
        CapabilityKeys = capabilities.ToFrozenSet(StringComparer.Ordinal);
    }

    public static AuditVisibilityRequirement Denied { get; } = new(false, false, []);

    public static AuditVisibilityRequirement AuditReader { get; } = new(true, true, []);

    public static AuditVisibilityRequirement Owner { get; } = new(false, true, []);

    public IReadOnlySet<string> CapabilityKeys { get; }

    public static AuditVisibilityRequirement OwnerOrAnyCapability(params string[] capabilities)
    {
        if (capabilities.Length == 0)
        {
            throw new ArgumentException(
                "At least one capability is required.",
                nameof(capabilities)
            );
        }

        return new(false, true, capabilities);
    }

    public bool Allows(AuditReaderContext reader) =>
        reader.HasAuditAccess
        && (
            _allowAuditReader
            || _allowOwner && reader.IsOwner
            || CapabilityKeys.Any(reader.Capabilities.Contains)
        );
}
