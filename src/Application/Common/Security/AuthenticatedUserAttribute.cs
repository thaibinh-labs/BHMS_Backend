namespace BHMS_Backend.Application.Common.Security;

/// <summary>
/// The request needs a signed-in, active user and nothing more, for example acting on the user's
/// own account. Every request carries either this marker or at least one
/// <see cref="AuthorizeAttribute"/>; the pipeline rejects anonymous callers for both.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class AuthenticatedUserAttribute : Attribute;
