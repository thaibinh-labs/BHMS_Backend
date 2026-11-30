using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Behaviours;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Behaviours;

public sealed class ResultPipelineTests
{
    [Test]
    public async Task RegisteredPipelineShouldAuthorizeBeforeValidationAndAuditDenialOnlyOnce()
    {
        var state = new ProbeState();
        using var host = CreateHost(state);
        using var scope = host.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var behaviourTypes = scope
            .ServiceProvider.GetServices<IPipelineBehavior<Probe, Result<string>>>()
            .Select(behaviour => behaviour.GetType().GetGenericTypeDefinition())
            .ToArray();
        behaviourTypes.ShouldBe(
            new[]
            {
                typeof(LoggingBehaviour<,>),
                typeof(AuthorizationBehaviour<,>),
                typeof(ValidationBehaviour<,>),
                typeof(TransactionBehaviour<,>),
            }
        );

        var forbidden = await sender.Send(new Probe(""));
        forbidden.Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        state.ValidationCalls.ShouldBe(0);
        state.HandlerCalls.ShouldBe(0);
        state.DenialWrites.ShouldBe(1);

        state.Allowed = true;
        var invalid = await sender.Send(new Probe(""));
        invalid.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        invalid.Error.FieldErrors.Keys.ShouldBe(["Name"]);
        state.ValidationCalls.ShouldBe(1);
        state.HandlerCalls.ShouldBe(0);
        state.DenialWrites.ShouldBe(1);

        (await sender.Send(new Probe("valid"))).Value.ShouldBe("handled");
        state.ValidationCalls.ShouldBe(2);
        state.HandlerCalls.ShouldBe(1);
        state.DenialWrites.ShouldBe(1);
    }

    [Test]
    public async Task HandlerFailuresShouldPassThroughWithoutAnExceptionBridge()
    {
        var state = new ProbeState { Allowed = true };
        using var host = CreateHost(state);
        using var scope = host.Services.CreateScope();
        var result = await scope
            .ServiceProvider.GetRequiredService<ISender>()
            .Send(new Probe("missing"));
        result.Error.Kind.ShouldBe(ApplicationErrorKind.NotFound);
        state.ValidationCalls.ShouldBe(1);
        state.HandlerCalls.ShouldBe(1);
        state.DenialWrites.ShouldBe(0);
    }

    [Test]
    public async Task DeniedAuditPersistenceFailureShouldPropagateInsteadOfBecomingARejection()
    {
        var failure = new InvalidOperationException("Audit persistence failed.");
        var state = new ProbeState { AuditFailure = failure };
        using var host = CreateHost(state);
        using var scope = host.Services.CreateScope();
        var actual = await Should.ThrowAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<ISender>().Send(new Probe(""))
        );
        actual.ShouldBeSameAs(failure);
        state.DenialWrites.ShouldBe(1);
        state.ValidationCalls.ShouldBe(0);
        state.HandlerCalls.ShouldBe(0);
    }

    [Test]
    public async Task AnonymousRequestsShouldStopBeforeValidationHandlerAndAudit()
    {
        var state = new ProbeState();
        using var host = CreateHost(state, authenticated: false);
        using var scope = host.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new Probe(""));
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Unauthenticated);
        state.ValidationCalls.ShouldBe(0);
        state.HandlerCalls.ShouldBe(0);
        state.DenialWrites.ShouldBe(0);
    }

    private static IHost CreateHost(ProbeState state, bool authenticated = true)
    {
        var builder = Host.CreateApplicationBuilder(
            new HostApplicationBuilderSettings { EnvironmentName = Environments.Production }
        );
        builder.Logging.ClearProviders();
        builder.Services.AddApplicationServices(builder.Configuration);
        var user = new Mock<IUser>();
        user.SetupGet(value => value.Id).Returns(authenticated ? Guid.NewGuid() : null);
        var access = new Mock<IAccessReader>();
        access
            .Setup(value =>
                value.GetAccessSnapshotAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(() =>
                new AuditActorSnapshot(
                    AuditActorKind.User,
                    user.Object.Id,
                    [],
                    state.Allowed ? [Capabilities.PropertyCreate] : []
                )
            );
        var writer = new Mock<IAuditEventWriter>();
        writer
            .Setup(value =>
                value.WriteDeniedAsync(
                    It.IsAny<ValidatedAuditEvent>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                (ValidatedAuditEvent denied, CancellationToken token) =>
                {
                    denied.Draft.ReasonCode.ShouldBe(AuditReasonCode.MissingCapability);
                    state.DenialWrites++;
                    return state.AuditFailure is null
                        ? Task.CompletedTask
                        : Task.FromException(state.AuditFailure);
                }
            );
        builder.Services.AddSingleton(user.Object);
        builder.Services.AddSingleton(access.Object);
        builder.Services.AddSingleton(writer.Object);
        builder.Services.AddSingleton(state);
        builder.Services.AddSingleton(
            new AuditCatalog(
                [new ProbeDefinitions()],
                AuditVisibilityRequirement.Owner,
                [typeof(Probe)]
            )
        );
        // Audited commands are transactional; a mocked transaction stands in for the database.
        var context = new Mock<IApplicationDbContext>();
        context
            .Setup(value => value.BeginSerializableTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Mock.Of<IApplicationTransaction>());
        builder.Services.AddSingleton(context.Object);
        builder.Services.AddSingleton(Mock.Of<IDatabaseExceptionClassifier>());
        builder.Services.AddSingleton(Mock.Of<IFileStore>());
        builder.Services.AddTransient<IRequestHandler<Probe, Result<string>>, ProbeHandler>();
        builder.Services.AddTransient<IValidator<Probe>, ProbeValidator>();
        return builder.Build();
    }

    public sealed class ProbeState
    {
        public bool Allowed { get; set; }
        public int ValidationCalls { get; set; }
        public int HandlerCalls { get; set; }
        public int DenialWrites { get; set; }
        public Exception? AuditFailure { get; set; }
    }

    [Audited("probe.create")]
    [Authorize(Capabilities.PropertyCreate)]
    public sealed record Probe(string Name) : IRequest<Result<string>>, ITransactionalRequest;

    private sealed class ProbeDefinitions : IAuditDefinitionProvider
    {
        public IEnumerable<AuditOperationDefinition> Definitions =>
            [new("probe.create", AuditResourceType.Property, [])];
    }

    public sealed class ProbeValidator : AbstractValidator<Probe>
    {
        public ProbeValidator(ProbeState state)
        {
            RuleFor(request => request.Name)
                .Custom(
                    (name, context) =>
                    {
                        state.ValidationCalls++;
                        if (string.IsNullOrWhiteSpace(name))
                        {
                            context.AddFailure("Required.");
                        }
                    }
                );
        }
    }

    public sealed class ProbeHandler(ProbeState state, IAuditScope audit)
        : IRequestHandler<Probe, Result<string>>
    {
        public Task<Result<string>> Handle(Probe request, CancellationToken cancellationToken)
        {
            state.HandlerCalls++;
            audit.Resource(Guid.NewGuid());
            return request.Name == "missing"
                ? Task.FromResult(
                    Result<string>.Failure(new ApplicationError(ApplicationErrorKind.NotFound))
                )
                : Task.FromResult(Result<string>.Success("handled"));
        }
    }
}
