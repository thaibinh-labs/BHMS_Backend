using AutoMapper;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Web.Endpoints;

namespace BHMS_Backend.Web.Mapping;

public sealed class CapabilityMappingProfile : Profile
{
    public CapabilityMappingProfile()
    {
        CreateMap<CapabilityDefinition, CapabilityAccessItem>()
            .ForCtorParam(nameof(CapabilityAccessItem.PropertyEligible), option => option.MapFrom(source =>
                CapabilityCatalog.IsPropertyEligible(source.Key)));
    }
}
