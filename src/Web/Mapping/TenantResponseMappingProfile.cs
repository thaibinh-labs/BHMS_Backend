using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Tenants;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class TenantResponseMappingProfile : Profile
{
    public TenantResponseMappingProfile()
    {
        CreateMap<TenantCreatedDto, TenantCreatedResponse>();
        CreateMap<TenantUpdatedDto, TenantUpdatedResponse>();
        CreateMap<TenantSummaryDto, TenantSummaryResponse>();
        CreateMap<PagedResult<TenantSummaryDto>, PageResponse<TenantSummaryResponse>>();
        CreateMap<EmergencyContactDto, EmergencyContactResponse>();
        CreateMap<IdentityDocumentDto, IdentityDocumentResponse>();
        CreateMap<TenantAttachmentDto, TenantAttachmentResponse>();
        CreateMap<TenantDto, TenantResponse>();
        CreateMap<TenantContractRoleDto, TenantContractRoleResponse>();
        CreateMap<TenantOccupancyDto, TenantOccupancyResponse>();
    }
}
