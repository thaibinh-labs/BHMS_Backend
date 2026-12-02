using BHMS_Backend.Application.Billing.Services.Auditing;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Billing;

namespace BHMS_Backend.Application.Billing.Services.Commands.CreateService;

public sealed class CreateServiceCommandHandler(IApplicationDbContext context, IAuditScope audit)
    : IRequestHandler<CreateServiceCommand, Result<ServiceChangedDto>>
{
    public async Task<Result<ServiceChangedDto>> Handle(
        CreateServiceCommand request,
        CancellationToken cancellationToken
    )
    {
        ServiceValues.TryParseCategory(request.Category, out var category);
        ServiceValues.TryParseTiming(request.Timing, out var timing);
        if (
            category is not ServiceCategory.Other
            && await context.Services.AnyAsync(
                service => service.PropertyId == request.PropertyId && service.Category == category,
                cancellationToken
            )
        )
        {
            return Result<ServiceChangedDto>.Failure(ServiceErrors.DuplicateUtility());
        }
        var (service, series) = ServiceDefinition.Create(
            request.PropertyId,
            request.Code,
            request.Name,
            category,
            request.SeriesName,
            timing
        );
        context.Services.Add(service);
        context.PolicySeries.Add(series);
        audit.Resource(service.Id);
        if (request.InitialPrice is { } price)
        {
            ServicePolicyVersion.TryParseMonth(price.StartMonth, out var month);
            ServiceValues.TryParseMethod(price.Method, out var method);
            // A first price that stops the service would make the service pointless.
            if (
                method == CalculationMethod.NotApplicable
                || !ServicePolicyVersion.Fits(category, timing, method)
            )
            {
                return Result<ServiceChangedDto>.Failure(ServiceErrors.MethodNotAllowed());
            }
            // A new series has no finalized charge and no other version, so it publishes at once.
            var version = ServicePolicyVersion.Create(
                series,
                category,
                month,
                method,
                price.UnitPrice,
                price.FixedAmount,
                null
            );
            version.Publish();
            context.PolicyVersions.Add(version);
            audit.Change(ServiceAuditDefinitions.VersionChanges(series, version, true));
        }
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<ServiceChangedDto>.Success(new(service.Id, service.Id, service.Version));
    }
}
