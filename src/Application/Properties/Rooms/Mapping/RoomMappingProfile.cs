using AutoMapper;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Mapping;

public sealed class RoomMappingProfile : Profile
{
    public RoomMappingProfile()
    {
        CreateMap<Room, RoomDto>()
            .ForCtorParam(
                nameof(RoomDto.Code),
                option => option.MapFrom(source => source.Code.Value)
            )
            .ForCtorParam(
                nameof(RoomDto.CurrentRentalAmount),
                option => option.MapFrom(source => source.CurrentRentalPrice.Amount)
            )
            .ForCtorParam(
                nameof(RoomDto.Status),
                option => option.MapFrom(source => source.Status.ToCanonicalValue())
            );
    }
}
