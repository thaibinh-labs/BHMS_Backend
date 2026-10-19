using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access.Auditing;

public sealed class UserAccessAuditSnapshot
{
    public UserAccessAuditSnapshot(
        bool isGlobalOwner,
        IEnumerable<PropertyAccessAssignment> assignments
    )
    {
        IsGlobalOwner = isGlobalOwner;
        Assignments = Array.AsReadOnly(
            assignments
                .Select(assignment =>
                    assignment with
                    {
                        ExtraCapabilities = Array.AsReadOnly(
                            assignment.ExtraCapabilities.ToArray()
                        ),
                    }
                )
                .ToArray()
        );
    }

    public bool IsGlobalOwner { get; }

    public IReadOnlyCollection<PropertyAccessAssignment> Assignments { get; }
}

public sealed class MemberAccessAuditSnapshot
{
    public MemberAccessAuditSnapshot(Guid? roleId, IEnumerable<string> grants)
    {
        RoleId = roleId;
        Grants = Array.AsReadOnly(grants.ToArray());
    }

    public Guid? RoleId { get; }

    public IReadOnlyCollection<string> Grants { get; }
}

public sealed class RoleAuditSnapshot
{
    public RoleAuditSnapshot(IEnumerable<string> capabilities, bool isActive)
    {
        Capabilities = Array.AsReadOnly(capabilities.ToArray());
        IsActive = isActive;
    }

    public IReadOnlyCollection<string> Capabilities { get; }

    public bool IsActive { get; }
}
