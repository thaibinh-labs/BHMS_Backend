using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

/// <summary>Owner only: the capability catalog, for editing roles.</summary>
[Authorize(Capabilities.AccessRolesManage)]
public sealed record GetCapabilitiesQuery : IRequest<Result<IReadOnlyList<CapabilityDefinition>>>;
