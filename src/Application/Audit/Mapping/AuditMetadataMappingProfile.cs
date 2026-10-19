using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Audit.Mapping;

public sealed class AuditMetadataMappingProfile : Profile
{
    public AuditMetadataMappingProfile()
    {
        CreateMap<AuditOption, AuditOptionDto>();
        CreateMap<AuditFilterOptions, AuditFilterOptionsDto>();
    }
}
