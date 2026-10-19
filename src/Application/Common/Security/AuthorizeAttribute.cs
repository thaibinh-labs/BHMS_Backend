namespace BHMS_Backend.Application.Common.Security;

/// <summary>
/// Specifies the class this attribute is applied to requires authorization.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
public sealed class AuthorizeAttribute : Attribute
{
    public AuthorizeAttribute(
        string capability,
        AuthorizationScope scope = AuthorizationScope.Global
    )
    {
        Capability = capability;
        Scope = scope;
    }

    public string Capability { get; }
    public AuthorizationScope Scope { get; }
}
