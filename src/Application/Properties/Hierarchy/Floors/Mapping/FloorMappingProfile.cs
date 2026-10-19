using AutoMapper;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Mapping;

public sealed class FloorMappingProfile : Profile
{
    public FloorMappingProfile()
    {
        CreateMap<Floor, FloorDto>()
            .ForCtorParam(
                nameof(FloorDto.Code),
                option => option.MapFrom(source => source.Code.Value)
            )
            .ForCtorParam(
                nameof(FloorDto.Status),
                option => option.MapFrom(source => source.Status.ToCanonicalValue())
            );
    }
}
