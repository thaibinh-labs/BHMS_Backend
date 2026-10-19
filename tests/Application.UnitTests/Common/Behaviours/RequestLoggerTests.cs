using System.Diagnostics;
using BHMS_Backend.Application.Common.Behaviours;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Observability;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Behaviours;

public class RequestLoggerTests
{
    private static readonly Guid ActorId = Guid.Parse("019b629d-8a20-7000-8000-000000000042");

    private const string Password = "Fake-Password-123!";
    private const string Token = "fake-access-token-value";
    private const string IdentityDocumentNumber = "079999999999";
    private const string Address = "123 Sensitive Street";
    private const string Proof = "data:image/png;base64,full-payment-proof";
    private const string Attachment = "identity-document-front.png";

    private Mock<IUser> _user = null!;
    private CollectingLogger<SensitiveRequest> _logger = null!;

    [SetUp]
    public void SetUp()
    {
        _user = new Mock<IUser>();
        _user.SetupGet(user => user.Id).Returns(ActorId);
        _logger = new CollectingLogger<SensitiveRequest>();
    }

    [Test]
    public async Task SuccessfulRequestShouldLogOnlyAllowlistedContext()
    {
        Activity? exportedActivity = null;
        using var listener = CreateListener(activity => exportedActivity = activity);
        using var incomingActivity = new Activity("incoming-request").Start();
        var behaviour = CreateBehaviour(slowThresholdMilliseconds: 10_000);

        var response = await behaviour.Handle(
            CreateSensitiveRequest(),
            _ => Task.FromResult("ok"),
            CancellationToken.None
        );

        response.ShouldBe("ok");
        var entry = _logger.Entries.ShouldHaveSingleItem();
        entry.EventId.Id.ShouldBe(1000);
        entry.Exception.ShouldBeNull();
        entry.Properties["UseCase"].ShouldBe(nameof(SensitiveRequest));
        entry.Properties["ActorId"].ShouldBe(ActorId.ToString("D"));
        entry.Properties["WorkflowId"].ShouldBe("workflow-2026-0001");
        entry.Properties["Outcome"].ShouldBe("Succeeded");
        entry.Properties["TraceId"].ShouldBe(incomingActivity.TraceId.ToString());
        AssertDoesNotContainSensitiveValues(_logger.Entries);

        exportedActivity.ShouldNotBeNull();
        exportedActivity.TraceId.ShouldBe(incomingActivity.TraceId);
        exportedActivity.Tags.Select(tag => tag.Value).ShouldNotContain(Password);
        exportedActivity.Tags.Select(tag => tag.Value).ShouldNotContain(IdentityDocumentNumber);
        exportedActivity.Tags.Select(tag => tag.Value).ShouldNotContain(Proof);
    }

    [Test]
    public async Task UnexpectedFailureShouldNotLogRequestOrExceptionMessage()
    {
        using var incomingActivity = new Activity("incoming-request").Start();
        var behaviour = CreateBehaviour(slowThresholdMilliseconds: 10_000);

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            behaviour.Handle(
                CreateSensitiveRequest(),
                _ =>
                    throw new InvalidOperationException(
                        $"Npgsql failed with password={Password} and proof={Proof}"
                    ),
                CancellationToken.None
            )
        );

        exception.Message.ShouldContain(Password);
        var entry = _logger.Entries.ShouldHaveSingleItem();
        entry.EventId.Id.ShouldBe(1001);
        entry.Exception.ShouldBeNull();
        entry.Properties["ExceptionType"].ShouldBe(nameof(InvalidOperationException));
        entry.Properties["Outcome"].ShouldBe("Failed");
        AssertDoesNotContainSensitiveValues(_logger.Entries);
    }

    [Test]
    public async Task SlowThresholdShouldComeFromOptions()
    {
        var behaviour = CreateBehaviour(slowThresholdMilliseconds: 1);

        await behaviour.Handle(
            CreateSensitiveRequest(),
            async _ =>
            {
                await Task.Delay(20);
                return "ok";
            },
            CancellationToken.None
        );

        _logger.Entries.Select(entry => entry.EventId.Id).ShouldBe([1000, 1002]);
        _logger.Entries[1].Properties["ThresholdMilliseconds"].ShouldBe(1);
        AssertDoesNotContainSensitiveValues(_logger.Entries);
    }

    private LoggingBehaviour<SensitiveRequest, string> CreateBehaviour(
        int slowThresholdMilliseconds
    )
    {
        return new LoggingBehaviour<SensitiveRequest, string>(
            _logger,
            _user.Object,
            Options.Create(
                new UseCaseObservabilityOptions
                {
                    SlowRequestThresholdMilliseconds = slowThresholdMilliseconds,
                }
            )
        );
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ResultOutcomesShouldClassifyLogsAndTracesWithoutExposingErrorMetadata(
        bool fail
    )
    {
        Activity? exported = null;
        using var listener = CreateListener(activity => exported = activity);
        var behaviour = new LoggingBehaviour<SensitiveRequest, Result<string>>(
            _logger,
            _user.Object,
            Options.Create(
                new UseCaseObservabilityOptions { SlowRequestThresholdMilliseconds = 10_000 }
            )
        );
        var expected = fail
            ? Result<string>.Failure(
                new ApplicationError(
                    ApplicationErrorKind.Concurrency,
                    Password,
                    currentVersion: Token,
                    denialReasonCode: IdentityDocumentNumber
                )
            )
            : Result<string>.Success("done");

        var actual = await behaviour.Handle(
            CreateSensitiveRequest(),
            _ => Task.FromResult(expected),
            CancellationToken.None
        );

        actual.ShouldBeSameAs(expected);
        var entry = _logger.Entries.ShouldHaveSingleItem();
        entry.Properties["Outcome"].ShouldBe(fail ? "Rejected" : "Succeeded");
        entry.Exception.ShouldBeNull();
        entry.Properties.ContainsKey("ExceptionType").ShouldBeFalse();
        AssertDoesNotContainSensitiveValues(_logger.Entries);
        exported.ShouldNotBeNull();
        exported.Status.ShouldBe(fail ? ActivityStatusCode.Unset : ActivityStatusCode.Ok);
        exported
            .GetTagItem(ApplicationObservability.OutcomeTag)
            .ShouldBe(fail ? "Rejected" : "Succeeded");
        var tags = string.Join(';', exported.TagObjects.Select(tag => $"{tag.Key}={tag.Value}"));
        tags.ShouldNotContain(Password);
        tags.ShouldNotContain(Token);
        tags.ShouldNotContain(IdentityDocumentNumber);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ResultRequestCancellationShouldRetainCanceledVersusFailedObservability(
        bool canceled
    )
    {
        using var source = new CancellationTokenSource();
        if (canceled)
        {
            source.Cancel();
        }
        var behaviour = new LoggingBehaviour<SensitiveRequest, Result<string>>(
            _logger,
            _user.Object,
            Options.Create(
                new UseCaseObservabilityOptions { SlowRequestThresholdMilliseconds = 10_000 }
            )
        );
        await Should.ThrowAsync<OperationCanceledException>(() =>
            behaviour.Handle(
                CreateSensitiveRequest(),
                _ => throw new OperationCanceledException(Password, source.Token),
                source.Token
            )
        );
        var entry = _logger.Entries.ShouldHaveSingleItem();
        entry.Properties["Outcome"].ShouldBe(canceled ? "Canceled" : "Failed");
        entry.Exception.ShouldBeNull();
        AssertDoesNotContainSensitiveValues(_logger.Entries);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AccountCommandsShouldKeepCredentialsOutOfStructuredLogsAndTraces(bool fail)
    {
        await CheckAccountCommandAsync(
            new CreateUserAccountCommand(
                new("private-profile@example.com", "Private profile name"),
                new(Password),
                new(true, []),
                "Onboarding"
            ),
            fail
        );
        await CheckAccountCommandAsync(
            new ResetUserPasswordCommand(Guid.NewGuid(), Guid.NewGuid(), Password, "Recovery"),
            fail
        );
        await CheckAccountCommandAsync(
            new ChangeOwnPasswordCommand(Guid.NewGuid(), Password, Token),
            fail
        );
    }

    private async Task CheckAccountCommandAsync<T>(T request, bool fail)
        where T : notnull
    {
        var logger = new CollectingLogger<T>();
        Activity? exported = null;
        using var listener = CreateListener(activity => exported = activity);
        var behaviour = new LoggingBehaviour<T, string>(
            logger,
            _user.Object,
            Options.Create(
                new UseCaseObservabilityOptions { SlowRequestThresholdMilliseconds = 10_000 }
            )
        );
        if (fail)
        {
            await Should.ThrowAsync<InvalidOperationException>(() =>
                behaviour.Handle(
                    request,
                    _ => throw new InvalidOperationException(Password),
                    CancellationToken.None
                )
            );
        }
        else
        {
            await behaviour.Handle(request, _ => Task.FromResult("ok"), CancellationToken.None);
        }
        AssertDoesNotContainSensitiveValues(logger.Entries);
        var logs = string.Join(';', logger.Entries.Select(entry => entry.Message));
        logs.ShouldNotContain("private-profile@example.com");
        logs.ShouldNotContain("Private profile name");
        exported.ShouldNotBeNull();
        var tags = string.Join(';', exported.TagObjects.Select(tag => $"{tag.Key}={tag.Value}"));
        tags.ShouldNotContain(Password);
        tags.ShouldNotContain(Token);
        tags.ShouldNotContain("private-profile@example.com");
        tags.ShouldNotContain("Private profile name");
    }

    private static SensitiveRequest CreateSensitiveRequest() =>
        new(
            Password,
            Token,
            IdentityDocumentNumber,
            Address,
            Proof,
            Attachment,
            WorkflowId: "workflow-2026-0001"
        );

    private static ActivityListener CreateListener(Action<Activity> onStopped)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ApplicationObservability.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = onStopped,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static void AssertDoesNotContainSensitiveValues(IEnumerable<LogEntry> entries)
    {
        var serializedLogs = string.Join(
            Environment.NewLine,
            entries.Select(entry =>
                string.Join(
                    " | ",
                    entry.Message,
                    entry.Exception?.ToString() ?? string.Empty,
                    string.Join(
                        ";",
                        entry.Properties.Select(property => $"{property.Key}={property.Value}")
                    )
                )
            )
        );

        foreach (
            var sensitiveValue in new[]
            {
                Password,
                Token,
                IdentityDocumentNumber,
                Address,
                Proof,
                Attachment,
            }
        )
        {
            serializedLogs.ShouldNotContain(sensitiveValue, Case.Sensitive);
        }
    }

    public sealed record SensitiveRequest(
        string Password,
        string Token,
        string IdentityDocumentNumber,
        string Address,
        string Proof,
        string Attachment,
        string WorkflowId
    ) : IWorkflowRequest;

    private sealed class CollectingLogger<T> : ILogger<T>
    {
        internal List<LogEntry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            var properties = state is IEnumerable<KeyValuePair<string, object?>> values
                ? values.ToDictionary(value => value.Key, value => value.Value)
                : new Dictionary<string, object?>();

            Entries.Add(
                new LogEntry(logLevel, eventId, formatter(state, exception), exception, properties)
            );
        }
    }

    private sealed record LogEntry(
        LogLevel Level,
        EventId EventId,
        string Message,
        Exception? Exception,
        IReadOnlyDictionary<string, object?> Properties
    );
}
