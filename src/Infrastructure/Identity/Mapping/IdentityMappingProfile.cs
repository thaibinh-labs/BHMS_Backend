using AutoMapper;
using BHMS_Backend.Application.Users;

namespace BHMS_Backend.Infrastructure.Identity.Mapping;

public sealed class IdentityMappingProfile : Profile
{
    public IdentityMappingProfile()
    {
        CreateMap<ApplicationUser, UserAccountSnapshot>()
            .ForCtorParam(
                nameof(UserAccountSnapshot.LoginIdentifier),
                option =>
                    option.MapFrom(source =>
                        source.UserName ?? source.Email ?? source.Id.ToString("D")
                    )
            )
            .ForCtorParam(
                nameof(UserAccountSnapshot.DisplayName),
                option =>
                    option.MapFrom(source =>
                        source.DisplayName
                        ?? source.UserName
                        ?? source.Email
                        ?? source.Id.ToString("D")
                    )
            );
    }
}
