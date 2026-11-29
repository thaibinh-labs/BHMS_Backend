using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

/// <summary>Owner only: the capability catalog, for reading what each fixed role grants.</summary>
[Authorize(Capabilities.AccessUsersManage)]
public sealed record GetCapabilitiesQuery : IRequest<Result<IReadOnlyList<CapabilityDefinition>>>;
