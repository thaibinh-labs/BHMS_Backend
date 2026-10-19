using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Properties;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings;
using BHMS_Backend.Application.Properties.Hierarchy.Floors;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class PropertyResponseMappingProfile : Profile
{
    public PropertyResponseMappingProfile()
    {
        CreateMap<PropertyDto, PropertyResponse>();
        CreateMap<PropertySummaryDto, PropertySummaryResponse>();
        CreateMap<PropertyStatusDto, PropertyStatusResponse>();
        CreateMap<BuildingDto, BuildingResponse>();
        CreateMap<FloorDto, FloorResponse>();
        CreateMap<PagedResult<PropertySummaryDto>, PageResponse<PropertySummaryResponse>>();
        CreateMap<PagedResult<BuildingDto>, PageResponse<BuildingResponse>>();
        CreateMap<PagedResult<FloorDto>, PageResponse<FloorResponse>>();
    }
}
