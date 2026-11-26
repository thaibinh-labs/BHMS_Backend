namespace BHMS_Backend.Web.Infrastructure.Errors;

public sealed class AuthenticationRequiredException()
    : InvalidOperationException("An authenticated user is required.");
