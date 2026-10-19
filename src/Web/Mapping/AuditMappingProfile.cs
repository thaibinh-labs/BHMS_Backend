using AutoMapper;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class AuditMappingProfile : Profile
{
    public AuditMappingProfile()
    {
        CreateMap<SearchAuditEventsRequest, GetAuditEventsQuery>();
        CreateMap<SearchAuditActorsRequest, GetAuditActorsQuery>();
        CreateMap<AuditSummaryDto, AuditSummaryResponse>();
        CreateMap<AuditChangeDto, AuditChangeResponse>();
        CreateMap<AuditActorRole, AuditActorRoleResponse>();
        CreateMap<AuditActorSnapshot, AuditActorAccessResponse>();
        // Detail input has already passed reader-specific masking in Application.
        CreateMap<AuditDetailDto, AuditDetailResponse>();
        CreateMap<AuditActorDto, AuditActorResponse>();
        CreateMap<AuditOptionDto, AuditOptionResponse>();
        CreateMap<AuditFilterOptionsDto, AuditFilterOptionsResponse>();
        CreateMap<AuditPage<AuditSummaryDto>, AuditPageResponse<AuditSummaryResponse>>();
        CreateMap<AuditPage<AuditActorDto>, AuditPageResponse<AuditActorResponse>>();
    }
}
