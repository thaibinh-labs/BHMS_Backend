using AutoMapper;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class AccessMappingProfile : Profile
{
    public AccessMappingProfile()
    {
        CreateMap<UserAccessDto, UserAccessResponse>();
        CreateMap<RoleAccessDto, RoleAccessResponse>();
        CreateMap<AccessUserSummaryDto, AccessUserSummaryResponse>();
        CreateMap<PropertyAccess, PropertyAccessResponse>();
        CreateMap<PagedResult<AccessUserSummaryDto>, PageResponse<AccessUserSummaryResponse>>();
    }
}
