using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

/// <summary>Self-service: the signed-in user's own access at one Property.</summary>
public sealed record GetCurrentPropertyAccessQuery(Guid PropertyId)
    : IRequest<Result<PropertyAccess>>;
