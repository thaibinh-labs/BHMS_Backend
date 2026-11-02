using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Properties.Messages;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Queries.GetPropertyRooms;

public sealed class GetPropertyRoomsQueryValidator : AbstractValidator<GetPropertyRoomsQuery>
{
    public GetPropertyRoomsQueryValidator()
    {
        Include(new PageRequestValidator<GetPropertyRoomsQuery>());
        RuleFor(query => query.PropertyId).NotEmpty();
        RuleFor(query => query.BuildingId).Must(value => value != Guid.Empty);
        RuleFor(query => query.FloorId).Must(value => value != Guid.Empty);
        RuleFor(query => query.IndependentOnly)
            .Must((query, value) => !value || (query.BuildingId is null && query.FloorId is null))
            .WithMessage(_ => PropertyMessages.IndependentRoomFilterConflict);
        RuleFor(query => query.Status)
            .Must(value =>
                value is null or "" || RoomStatusExtensions.TryFromCanonicalValue(value, out _)
            );
        RuleFor(query => query.TypeLabel)
            .Must(value =>
                value is null
                || value.Trim().Length <= Room.TypeLabelMaxLength && !value.Any(char.IsControl)
            );
        RuleFor(query => query.Search)
            .Must(value =>
                value is null
                || value.Trim().Length <= PropertyQueryLimits.SearchMaxLength
                    && !value.Any(char.IsControl)
            );
    }
}
