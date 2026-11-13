using AutoMapper;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class UserAccountMappingProfile : Profile
{
    public UserAccountMappingProfile()
    {
        // Malformed null collections must reach Application validation rather than become empty arrays.
        AllowNullCollections = true;
        CreateMap<UserProfileRequest, UserProfile>();
        CreateMap<InitialCredentialsRequest, InitialCredentials>();
        CreateMap<InitialUserAccessRequest, InitialUserAccess>();
        CreateMap<PropertyAccessAssignmentContract, PropertyAccessAssignment>();
        CreateMap<CreateUserAccountRequest, CreateUserAccountCommand>();
        CreateMap<ChangeOwnPasswordRequest, ChangeOwnPasswordCommand>();
        CreateMap<PropertyAccessAssignment, PropertyAccessAssignmentContract>();
        CreateMap<UserAccountDto, UserAccountResponse>();
        CreateMap<CurrentUserDto, CurrentUserResponse>();
    }
}
