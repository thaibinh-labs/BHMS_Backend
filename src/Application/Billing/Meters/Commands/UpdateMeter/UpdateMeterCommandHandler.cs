using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Billing.Meters.Commands.UpdateMeter;

public sealed class UpdateMeterCommandHandler(IApplicationDbContext context, IAuditScope audit)
    : IRequestHandler<UpdateMeterCommand, Result<MeterChangedDto>>
{
    public async Task<Result<MeterChangedDto>> Handle(
        UpdateMeterCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await context.Meters.FindInPropertyAsync(
            request.PropertyId,
            request.MeterId,
            cancellationToken
        );
        if (loaded.IsFailure)
        {
            return Result<MeterChangedDto>.Failure(loaded.Error);
        }
        var meter = loaded.Value;
        if (meter.Version != request.Version)
        {
            return Result<MeterChangedDto>.Failure(MeterErrors.Concurrency());
        }

        meter.UpdateDetails(request.Code, request.Serial, request.Note);
        if (audit.Changed(meter).Count == 0)
        {
            // Nothing changed: no new version and no audit.
            audit.Skip();
            return Result<MeterChangedDto>.Success(meter.ToChangedDto());
        }
        context.SetOriginalVersion(meter, request.Version);
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<MeterChangedDto>.Success(meter.ToChangedDto());
    }
}
