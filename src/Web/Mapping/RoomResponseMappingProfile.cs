using AutoMapper;
using BHMS_Backend.Application.Properties.Rooms;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class RoomResponseMappingProfile : Profile
{
    public RoomResponseMappingProfile()
    {
        CreateMap<RoomDto, RoomResponse>();
        CreateMap<RoomReadDto, RoomReadResponse>();
        CreateMap<
            BHMS_Backend.Application.Common.Pagination.PagedResult<RoomReadDto>,
            PageResponse<RoomReadResponse>
        >();
    }
}
