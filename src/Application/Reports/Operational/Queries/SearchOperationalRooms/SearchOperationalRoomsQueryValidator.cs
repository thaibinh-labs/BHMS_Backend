using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalRooms;

public sealed class SearchOperationalRoomsQueryValidator
    : AbstractValidator<SearchOperationalRoomsQuery>
{
    public SearchOperationalRoomsQueryValidator()
    {
        Include(new PageRequestValidator<SearchOperationalRoomsQuery>());
        Include(new ReportSelectionValidator<SearchOperationalRoomsQuery>());
        RuleFor(query => query.BuildingId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.FloorId)
            .Must(value => value != Guid.Empty)
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(query => query.Status)
            .Must(value =>
                value is null or "" || RoomStatusExtensions.TryFromCanonicalValue(value, out _)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(query => query.TypeLabel)
            .Must(value =>
                value is null
                || value.Trim().Length <= Room.TypeLabelMaxLength && !value.Any(char.IsControl)
            )
            .WithMessage(_ => CommonMessages.ValueInvalid);
    }
}
