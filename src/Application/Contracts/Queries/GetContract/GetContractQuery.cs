using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Queries.GetContract;

[Authorize(Capabilities.ContractRead, AuthorizationScope.Property)]
public sealed record GetContractQuery(Guid PropertyId, Guid ContractId)
    : IRequest<Result<ContractDto>>,
        IPropertyRequest;
