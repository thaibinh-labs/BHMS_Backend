using AutoMapper;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Queries.GetProperties;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Mapping;

public sealed class PropertyMappingProfile : Profile
{
    public PropertyMappingProfile()
    {
        CreateMap<Property, CreatePropertyResult>()
            .ForCtorParam(nameof(CreatePropertyResult.Code), option => option.MapFrom(source => source.Code.Value))
            .ForCtorParam(nameof(CreatePropertyResult.Status), option => option.MapFrom(source => source.Status.ToCanonicalValue()));

        CreateMap<Property, PropertyListItem>()
            .ForCtorParam(nameof(PropertyListItem.Code), option => option.MapFrom(source => source.Code.Value))
            .ForCtorParam(nameof(PropertyListItem.Status), option => option.MapFrom(source => source.Status.ToCanonicalValue()));

        CreateMap<Property, PropertyStatusResult>()
            .ForCtorParam(nameof(PropertyStatusResult.Code), option => option.MapFrom(source => source.Code.Value))
            .ForCtorParam(nameof(PropertyStatusResult.Status), option => option.MapFrom(source => source.Status.ToCanonicalValue()));
    }
}
