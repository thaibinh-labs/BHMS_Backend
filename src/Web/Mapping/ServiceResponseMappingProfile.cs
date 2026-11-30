using AutoMapper;
using BHMS_Backend.Application.Billing.Services;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class ServiceResponseMappingProfile : Profile
{
    public ServiceResponseMappingProfile()
    {
        CreateMap<ServiceChangedDto, ServiceChangedResponse>();
        CreateMap<PolicyVersionDto, PolicyVersionResponse>();
        CreateMap<PolicySeriesDto, PolicySeriesResponse>();
        CreateMap<ServiceDto, ServiceResponse>();
    }
}
