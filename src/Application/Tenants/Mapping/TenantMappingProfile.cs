using AutoMapper;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Mapping;

/// <summary>Owned values only; which fields a reader sees stays explicit in the use case.</summary>
public sealed class TenantMappingProfile : Profile
{
    public TenantMappingProfile()
    {
        CreateMap<EmergencyContact, EmergencyContactDto>();
        CreateMap<IdentityDocument, IdentityDocumentDto>();
    }
}
