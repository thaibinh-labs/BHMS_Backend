using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;
using MediatR;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Behaviours;

public sealed class TransactionalHandlerArchitectureTests
{
    // Access comes from ICurrentAccess and the transaction from the pipeline, so a transactional
    // handler needs none of these. Without them it cannot look access up again
    // (GetPropertyAccessAsync) or run its own mutation (MutationExecutor, MutationAudit).
    private static readonly Type[] s_forbidden =
    [
        typeof(IAccessReader),
        typeof(IPropertyScopeResolver),
        typeof(MutationExecutor),
        typeof(AccessMutationRunner),
        typeof(UserAccountMutationRunner),
    ];

    [Test]
    public void TransactionalCommandHandlersShouldNotLookUpAccessOrRunTheirOwnMutation()
    {
        var handlers = typeof(ITransactionalRequest)
            .Assembly.GetTypes()
            .Where(type => !type.IsAbstract)
            .Where(type =>
                type.GetInterfaces()
                    .Any(contract =>
                        contract.IsGenericType
                        && contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
                        && typeof(ITransactionalRequest).IsAssignableFrom(
                            contract.GetGenericArguments()[0]
                        )
                    )
            );

        foreach (var handler in handlers)
        {
            handler
                .GetConstructors()
                .SelectMany(constructor => constructor.GetParameters())
                .Select(parameter => parameter.ParameterType)
                .Intersect(s_forbidden)
                .ShouldBeEmpty(handler.FullName);
        }
    }
}
