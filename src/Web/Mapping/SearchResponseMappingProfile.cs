using AutoMapper;
using BHMS_Backend.Application.Reports.Search;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class SearchResponseMappingProfile : Profile
{
    public SearchResponseMappingProfile()
    {
        CreateMap<SearchItemDto, SearchItemResponse>();
        CreateMap<SearchGroupDto, SearchGroupResponse>();
        CreateMap<SearchResultDto, SearchResponse>();
    }
}
