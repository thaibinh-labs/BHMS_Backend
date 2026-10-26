using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditFilterOptionsQueryHandler(
    AuditReadAccess readAccess,
    AuditContractCatalog catalog,
    IMapper mapper
) : IRequestHandler<GetAuditFilterOptionsQuery, Result<AuditFilterOptionsDto>>
{
    public async Task<Result<AuditFilterOptionsDto>> Handle(
        GetAuditFilterOptionsQuery request,
        CancellationToken cancellationToken
    )
    {
        var authorization = await readAccess.AuthorizeAsync(null, cancellationToken);
        if (authorization.IsFailure)
        {
            return Result<AuditFilterOptionsDto>.Failure(authorization.Error);
        }

        var reader = authorization.Value;

        var unchanged = await readAccess.EnsureUnchangedAsync(
            reader.ReaderId,
            reader.Version,
            cancellationToken
        );
        if (unchanged.IsFailure)
        {
            return Result<AuditFilterOptionsDto>.Failure(unchanged.Error);
        }

        return Result<AuditFilterOptionsDto>.Success(
            mapper.Map<AuditFilterOptionsDto>(catalog.Options)
        );
    }
}
