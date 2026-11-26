using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

internal static class MemberAccessDocuments
{
    // A confirmation never shows a raw id when the account has a name.
    public static async Task<Result<MemberAccessDto>> ToDtoAsync(
        PropertyAccess access,
        Guid userId,
        IUserAccountStore accounts,
        CancellationToken cancellationToken
    )
    {
        var member = await accounts.GetAsync(userId, cancellationToken);
        return Result<MemberAccessDto>.Success(
            new MemberAccessDto(access, member?.DisplayName ?? userId.ToString("D"))
        );
    }
}
