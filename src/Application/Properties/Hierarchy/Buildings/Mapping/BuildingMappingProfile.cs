using AutoMapper;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Mapping;

public sealed class BuildingMappingProfile : Profile
{
    public BuildingMappingProfile()
    {
        CreateMap<Building, BuildingDto>()
            .ForCtorParam(
                nameof(BuildingDto.Code),
                option => option.MapFrom(source => source.Code.Value)
            )
            .ForCtorParam(
                nameof(BuildingDto.Status),
                option => option.MapFrom(source => source.Status.ToCanonicalValue())
            );
    }
}
