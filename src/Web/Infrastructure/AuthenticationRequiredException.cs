namespace BHMS_Backend.Web.Infrastructure;

public sealed class AuthenticationRequiredException()
    : InvalidOperationException("An authenticated user is required.");
