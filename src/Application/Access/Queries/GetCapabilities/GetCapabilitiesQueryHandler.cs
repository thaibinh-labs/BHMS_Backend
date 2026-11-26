using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

public sealed class GetCapabilitiesQueryHandler
    : IRequestHandler<GetCapabilitiesQuery, Result<IReadOnlyList<CapabilityDefinition>>>
{
    public Task<Result<IReadOnlyList<CapabilityDefinition>>> Handle(
        GetCapabilitiesQuery request,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult(Result<IReadOnlyList<CapabilityDefinition>>.Success(CapabilityCatalog.All));
}
