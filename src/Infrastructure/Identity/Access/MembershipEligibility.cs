using System.Linq.Expressions;

namespace BHMS_Backend.Infrastructure.Identity;

/// <summary>
/// The one membership eligibility rule: an active, unprotected role that is either
/// a custom role of the same Property or a shared default (Manager, Cashier). The seeder creates
/// the only default roles and the Owner default is the protected one, so names aren't compared.
/// Translated by EF for reads; compiled for the write path and the save-time invariant.
/// </summary>
internal static class MembershipEligibility
{
    public static readonly Expression<Func<RoleAtProperty, bool>> Assignable = candidate =>
        candidate.Role.IsActive
        && !candidate.Role.IsProtected
        && (
            candidate.Role.PropertyId == candidate.PropertyId && !candidate.Role.IsDefault
            || candidate.Role.PropertyId == null && candidate.Role.IsDefault
        );

    private static readonly Func<RoleAtProperty, bool> s_isAssignable = Assignable.Compile();

    public static bool IsAssignable(ApplicationRole role, Guid propertyId) =>
        s_isAssignable(new RoleAtProperty { Role = role, PropertyId = propertyId });

    internal sealed class RoleAtProperty
    {
        public required ApplicationRole Role { get; init; }

        public required Guid PropertyId { get; init; }
    }
}
