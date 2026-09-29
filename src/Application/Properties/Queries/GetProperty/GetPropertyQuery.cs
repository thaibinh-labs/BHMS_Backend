using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;

namespace BHMS_Backend.Application.Properties.Queries.GetProperty;

[Authorize(Capabilities.PropertyRead)]
public sealed record GetPropertyQuery(Guid PropertyId) : IRequest<CreatePropertyResult>;
