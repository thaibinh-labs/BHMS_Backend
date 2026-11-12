using System.Reflection;
using BHMS_Backend.Application.Common.Security;
using MediatR;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Security;

/// <summary>Every request states its authorization, so none reaches a handler by omission.</summary>
public sealed class RequestAuthorizationTests
{
    private static readonly Type[] s_requests = typeof(AuthorizeAttribute)
        .Assembly.GetTypes()
        .Where(type => !type.IsAbstract && typeof(IBaseRequest).IsAssignableFrom(type))
        .ToArray();

    [Test]
    public void EveryRequestShouldDeclareCapabilitiesOrAuthenticatedUser()
    {
        s_requests.ShouldNotBeEmpty();

        s_requests
            .Where(type =>
                !type.IsDefined(typeof(AuthorizeAttribute))
                && !type.IsDefined(typeof(AuthenticatedUserAttribute))
            )
            .Select(type => type.FullName)
            .ShouldBeEmpty();
    }

    [Test]
    public void AuthenticatedUserShouldNotBeCombinedWithCapabilities() =>
        s_requests
            .Where(type =>
                type.IsDefined(typeof(AuthorizeAttribute))
                && type.IsDefined(typeof(AuthenticatedUserAttribute))
            )
            .Select(type => type.FullName)
            .ShouldBeEmpty();
}
