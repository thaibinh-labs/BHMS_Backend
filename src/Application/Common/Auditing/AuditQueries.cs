using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Auditing;

[Authorize(Capabilities.AuditRead)]
public sealed record SearchAuditEventsQuery(Guid? PropertyId = null, string? ResourceType = null,
    Guid? ResourceId = null, string? Action = null, string? Outcome = null, int Page = 1, int PageSize = 20)
    : IRequest<AuditReadPage>;

public sealed class SearchAuditEventsQueryValidator : AbstractValidator<SearchAuditEventsQuery>
{
    public SearchAuditEventsQueryValidator()
    {
        RuleFor(x => x.ResourceType).Must(x => x is null || (x.Trim().Length is > 0 and <= 100))
            .WithMessage("Resource type must contain 1 to 100 characters.").OverridePropertyName("resourceType");
        RuleFor(x => x.Action).Must(x => x is null || (x.Trim().Length is > 0 and <= 160))
            .WithMessage("Action must contain 1 to 160 characters.").OverridePropertyName("action");
        RuleFor(x => x.Outcome).Must(x => x is null or "Succeeded" or "Denied")
            .WithMessage("Outcome must be 'Succeeded' or 'Denied'.").OverridePropertyName("outcome");
        RuleFor(x => x.Page).InclusiveBetween(1, int.MaxValue / 100).OverridePropertyName("page");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).OverridePropertyName("pageSize");
    }
}

public sealed class SearchAuditEventsQueryHandler(IApplicationDbContext db, IUser user,
    IPropertyScopeResolver scopeResolver, IAuditReadStore store) : IRequestHandler<SearchAuditEventsQuery, AuditReadPage>
{
    public async Task<AuditReadPage> Handle(SearchAuditEventsQuery request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginSerializableTransactionAsync(cancellationToken);
        try
        {
            var userId = user.Id ?? throw new UnauthorizedAccessException();
            var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
            if (!scope.HasGlobalAccess && request.PropertyId is Guid propertyId
                && !scope.PropertyIds.Contains(propertyId))
                throw new NotFoundException("Property", propertyId.ToString("D"));

            var page = await store.SearchAsync(new AuditReadFilter(request.PropertyId,
                    request.ResourceType?.Trim(), request.ResourceId, request.Action?.Trim(), request.Outcome,
                    request.Page, request.PageSize), scope.HasGlobalAccess, scope.PropertyIds, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return page;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
