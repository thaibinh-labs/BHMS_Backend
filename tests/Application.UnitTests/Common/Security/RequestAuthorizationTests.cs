using System.Reflection;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;
using MediatR;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Security;

/// <summary>Every request states its authorization, so none reaches a handler by omission.</summary>
public sealed class RequestAuthorizationTests
{
    // Self-service requests act only on the caller's own account: they need a signed-in user,
    // which the pipeline requires for every request, and no capability. Adding one means adding
    // it here.
    private static readonly Type[] s_selfService =
    [
        typeof(ChangeOwnPasswordCommand),
        typeof(GetCurrentPropertyAccessQuery),
        typeof(GetCurrentUserQuery),
        typeof(LogoutCommand),
    ];

    private static readonly Type[] s_requests = typeof(AuthorizeAttribute)
        .Assembly.GetTypes()
        .Where(type => !type.IsAbstract && typeof(IBaseRequest).IsAssignableFrom(type))
        .ToArray();

    [Test]
    public void EveryRequestShouldDeclareCapabilitiesOrBeSelfService()
    {
        s_requests.ShouldNotBeEmpty();

        s_requests
            .Where(type =>
                !type.IsDefined(typeof(AuthorizeAttribute)) && !s_selfService.Contains(type)
            )
            .Select(type => type.FullName)
            .ShouldBeEmpty();
    }

    [Test]
    public void SelfServiceRequestsShouldNotDeclareCapabilities() =>
        s_selfService
            .Where(type => type.IsDefined(typeof(AuthorizeAttribute)))
            .Select(type => type.FullName)
            .ShouldBeEmpty();
}
