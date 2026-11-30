using AutoMapper;
using BHMS_Backend.Application.Billing.Meters;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class MeterResponseMappingProfile : Profile
{
    public MeterResponseMappingProfile()
    {
        CreateMap<MeterChangedDto, MeterChangedResponse>();
        CreateMap<MeterRoomDto, MeterRoomResponse>();
        CreateMap<MeterSummaryDto, MeterSummaryResponse>();
        CreateMap<PagedResult<MeterSummaryDto>, PageResponse<MeterSummaryResponse>>();
        CreateMap<MeterReadingDto, MeterReadingResponse>();
        CreateMap<MeterDto, MeterResponse>();
    }
}
