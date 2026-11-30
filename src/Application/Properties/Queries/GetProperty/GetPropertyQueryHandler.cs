using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Properties.Queries.GetProperty;

public sealed class GetPropertyQueryHandler(IApplicationDbContext context, IMapper mapper)
    : IRequestHandler<GetPropertyQuery, Result<PropertyDto>>
{
    public async Task<Result<PropertyDto>> Handle(
        GetPropertyQuery request,
        CancellationToken cancellationToken
    )
    {
        var property = await context
            .Properties.AsNoTracking()
            .Where(candidate => candidate.Id == request.PropertyId)
            .ProjectTo<PropertyDto>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(cancellationToken);

        return property is null
            ? Result<PropertyDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Property, request.PropertyId)
            )
            : Result<PropertyDto>.Success(property);
    }
}
