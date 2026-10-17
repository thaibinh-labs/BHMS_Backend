using AutoMapper;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Infrastructure.Identity;

namespace BHMS_Backend.Infrastructure.Auditing.Mapping;

public sealed class AuditReadMappingProfile : Profile
{
    public AuditReadMappingProfile()
    {
        CreateMap<AuditEvent, AuditSummary>();
        CreateMap<ApplicationUser, AuditActorItem>()
            .ForCtorParam(nameof(AuditActorItem.DisplayName), option => option.MapFrom(source => source.DisplayName ?? ""));
    }
}
