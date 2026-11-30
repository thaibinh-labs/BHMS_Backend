using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Audit;

public sealed class GetAuditFilterOptionsQueryHandler(
    AuditReadAccess readAccess,
    AuditCatalog catalog,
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

        return Result<AuditFilterOptionsDto>.Success(
            mapper.Map<AuditFilterOptionsDto>(catalog.Options)
        );
    }
}
