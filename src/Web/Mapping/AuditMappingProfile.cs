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
        CreateMap<AuditCurrentIdentityDto, AuditCurrentIdentityResponse>();
        CreateMap<AuditSummaryDto, AuditSummaryResponse>()
            .ForCtorParam(
                nameof(AuditSummaryResponse.Actor),
                option =>
                    option.MapFrom(source => new AuditEventActorResponse(
                        source.ActorKind,
                        source.ActorId,
                        source.ActorDisplayName
                    ))
            )
            .ForCtorParam(
                nameof(AuditSummaryResponse.Resource),
                option =>
                    option.MapFrom(source => new AuditResourceResponse(
                        source.ResourceType,
                        source.ResourceId,
                        source.ResourceReference,
                        source.CurrentResource == null
                            ? null
                            : new AuditCurrentIdentityResponse(
                                source.CurrentResource.Code,
                                source.CurrentResource.Name
                            )
                    ))
            )
            .ForCtorParam(
                nameof(AuditSummaryResponse.Property),
                option =>
                    option.MapFrom(source =>
                        source.PropertyId.HasValue
                            ? new AuditPropertyResponse(
                                source.PropertyId.Value,
                                source.CurrentProperty == null
                                    ? null
                                    : new AuditCurrentIdentityResponse(
                                        source.CurrentProperty.Code,
                                        source.CurrentProperty.Name
                                    )
                            )
                            : null
                    )
            );
        CreateMap<AuditChangeDto, AuditChangeResponse>();
        CreateMap<AuditReferenceDto, AuditReferenceResponse>();
        CreateMap<AuditActorRole, AuditActorRoleResponse>();

        // Detail input has already passed reader-specific masking in Application.
        CreateMap<AuditDetailDto, AuditDetailResponse>()
            .ForCtorParam(
                nameof(AuditDetailResponse.ActorAccessSnapshot),
                option =>
                    option.MapFrom(source => new AuditActorAccessSnapshotResponse(
                        source.Actor.Kind,
                        source.Actor.Id,
                        source
                            .Actor.Roles.Select(role => new AuditActorRoleResponse(
                                role.Id,
                                role.Name
                            ))
                            .ToArray(),
                        source.Actor.Capabilities,
                        source.IsActorAccessRedacted
                    ))
            );
        CreateMap<AuditActorDto, AuditActorResponse>();
        CreateMap<AuditOptionDto, AuditOptionResponse>();
        CreateMap<AuditFilterOptionsDto, AuditFilterOptionsResponse>();
        CreateMap<AuditPage<AuditSummaryDto>, AuditPageResponse<AuditSummaryResponse>>();
        CreateMap<AuditPage<AuditActorDto>, AuditPageResponse<AuditActorResponse>>();
    }
}
