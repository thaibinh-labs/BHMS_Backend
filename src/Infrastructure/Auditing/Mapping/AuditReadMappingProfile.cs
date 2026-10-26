using AutoMapper;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Infrastructure.Identity;

namespace BHMS_Backend.Infrastructure.Auditing.Mapping;

public sealed class AuditReadMappingProfile : Profile
{
    public AuditReadMappingProfile()
    {
        CreateMap<AuditEvent, AuditSummaryDto>()
            .ForCtorParam(
                nameof(AuditSummaryDto.ActorDisplayName),
                option => option.MapFrom(_ => (string?)null)
            )
            .ForMember(destination => destination.ActorDisplayName, option => option.Ignore())
            .ForCtorParam(
                nameof(AuditSummaryDto.CurrentProperty),
                option => option.MapFrom(_ => (AuditCurrentIdentityDto?)null)
            )
            .ForMember(destination => destination.CurrentProperty, option => option.Ignore())
            .ForCtorParam(
                nameof(AuditSummaryDto.CurrentResource),
                option => option.MapFrom(_ => (AuditCurrentIdentityDto?)null)
            )
            .ForMember(destination => destination.CurrentResource, option => option.Ignore());
        CreateMap<ApplicationUser, AuditActorDto>()
            .ForCtorParam(
                nameof(AuditActorDto.DisplayName),
                option => option.MapFrom(source => source.DisplayName ?? "")
            );
    }
}
