using AutoMapper;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Mapping;

public sealed class PropertyMappingProfile : Profile
{
    public PropertyMappingProfile()
    {
        CreateMap<Property, PropertyDto>()
            .ForCtorParam(
                nameof(PropertyDto.Code),
                option => option.MapFrom(source => source.Code.Value)
            )
            .ForCtorParam(
                nameof(PropertyDto.Status),
                option => option.MapFrom(source => source.Status.ToCanonicalValue())
            );

        CreateMap<Property, PropertySummaryDto>()
            .ForCtorParam(
                nameof(PropertySummaryDto.Code),
                option => option.MapFrom(source => source.Code.Value)
            )
            .ForCtorParam(
                nameof(PropertySummaryDto.Status),
                option => option.MapFrom(source => source.Status.ToCanonicalValue())
            );

        CreateMap<Property, PropertyStatusDto>()
            .ForCtorParam(
                nameof(PropertyStatusDto.Code),
                option => option.MapFrom(source => source.Code.Value)
            )
            .ForCtorParam(
                nameof(PropertyStatusDto.Status),
                option => option.MapFrom(source => source.Status.ToCanonicalValue())
            );
    }
}
