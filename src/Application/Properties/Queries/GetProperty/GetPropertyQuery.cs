using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Queries.GetProperty;

[Authorize(Capabilities.PropertyRead, AuthorizationScope.Property)]
public sealed record GetPropertyQuery(Guid PropertyId)
    : IRequest<Result<PropertyDto>>,
        IPropertyRequest;
