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
        Assignments = Array.AsReadOnly(assignments.ToArray());
    }

    public bool IsGlobalOwner { get; }

    public IReadOnlyCollection<PropertyAccessAssignment> Assignments { get; }
}
