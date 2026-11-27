using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Behaviours;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Behaviours;

public sealed class TransactionBehaviourTests
{
    private const string Constraint = "IX_Things_Code";

    private readonly List<string> _events = [];
    private Mock<IApplicationDbContext> _context = null!;
    private Mock<IDatabaseExceptionClassifier> _classifier = null!;
    private Mock<IAuditEventWriter> _writer = null!;
    private CurrentAccess _currentAccess = null!;
    private Mock<IFileStore> _files = null!;
    private PendingFileDeletes _pendingFiles = null!;

    [SetUp]
    public void SetUp()
    {
        _events.Clear();
        _context = new Mock<IApplicationDbContext>(MockBehavior.Strict);
        _classifier = new Mock<IDatabaseExceptionClassifier>();
        _writer = new Mock<IAuditEventWriter>(MockBehavior.Strict);
        _writer
            .Setup(writer =>
                writer.WriteDeniedAsync(
                    It.IsAny<ValidatedAuditEvent>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(() => _events.Add("deny"))
            .Returns(Task.CompletedTask);
        _writer
            .Setup(writer => writer.StageSucceeded(It.IsAny<ValidatedAuditEvent>()))
            .Callback(() => _events.Add("stage"));
        _currentAccess = new CurrentAccess();
        _files = new Mock<IFileStore>(MockBehavior.Strict);
        _files
            .Setup(files =>
                files.DeleteAfterCommitAsync(
                    It.IsAny<IEnumerable<string>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(
                (IEnumerable<string> keys, CancellationToken _) =>
                    _events.Add("delete " + string.Join(',', keys))
            )
            .Returns(Task.CompletedTask);
        _pendingFiles = new PendingFileDeletes();
        _currentAccess.SetAuditActor(Actor);
        var transaction = new Mock<IApplicationTransaction>(MockBehavior.Strict);
        transaction
            .Setup(item => item.CommitAsync(It.IsAny<CancellationToken>()))
            .Returns(Record("commit"));
        transaction
            .Setup(item => item.RollbackAsync(It.IsAny<CancellationToken>()))
            .Returns(Record("rollback"));
        transaction
            .Setup(item => item.DisposeAsync())
            .Returns(() =>
            {
                _events.Add("dispose");
                return ValueTask.CompletedTask;
            });
        _context
            .Setup(context =>
                context.BeginSerializableTransactionAsync(It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(() =>
            {
                _events.Add("begin");
                return transaction.Object;
            });
        _context
            .Setup(context => context.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                _events.Add("save");
                return 1;
            });
        _context.Setup(context => context.ClearTracking()).Callback(() => _events.Add("clear"));
    }

    [Test]
    public async Task SuccessShouldSaveAndCommitOnce()
    {
        var result = await Run(new Command(), () => Result<int>.Success(7));

        result.Value.ShouldBe(7);
        _events.ShouldBe(["begin", "handle", "save", "commit", "dispose"]);
    }

    [Test]
    public async Task AuditedSuccessShouldStageItsEventBeforeSaving()
    {
        _currentAccess.SetUser(Guid.NewGuid());

        await Run(new OwnAccountCommand(), () => Result<int>.Success(7));

        _events.ShouldBe(["begin", "handle", "stage", "save", "commit", "dispose"]);
    }

    [Test]
    public async Task RejectionShouldRollBackWithoutSaving()
    {
        var error = ApplicationErrors.Validation("name", "Required.");

        var result = await Run(new Command(), () => Result<int>.Failure(error));

        result.Error.ShouldBeSameAs(error);
        _events.ShouldBe(["begin", "handle", "rollback", "dispose", "clear"]);
    }

    [Test]
    public async Task WriteConflictShouldReturnConcurrencyAfterOneAttempt()
    {
        var conflict = new InvalidOperationException("conflict");
        _classifier.Setup(item => item.IsSerializationFailure(conflict)).Returns(true);

        var result = await Run(new Command(), () => throw conflict);

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        _events.ShouldBe(["begin", "handle", "rollback", "dispose", "clear"]);
    }

    [Test]
    public async Task NamedUniqueViolationShouldReturnTheCommandsDuplicateError()
    {
        var violation = new InvalidOperationException("duplicate");
        var duplicate = ApplicationErrors.Duplicate("Taken.");
        _classifier
            .Setup(item => item.IsUniqueConstraintViolation(violation, Constraint))
            .Returns(true);

        var result = await Run(
            new Command(
                new Dictionary<string, Func<ApplicationError>> { [Constraint] = () => duplicate }
            ),
            () => throw violation
        );

        result.Error.ShouldBeSameAs(duplicate);
    }

    [Test]
    public async Task UnknownFailureShouldPropagateAfterRollback()
    {
        var failure = new InvalidOperationException("unknown");

        (
            await Should.ThrowAsync<InvalidOperationException>(() =>
                Run(new Command(), () => throw failure)
            )
        ).ShouldBeSameAs(failure);
        _events.ShouldBe(["begin", "handle", "rollback", "dispose", "clear"]);
    }

    [Test]
    public async Task ReasonedRejectionShouldBeAuditedAsDeniedAfterCleanup()
    {
        AuditEventDraft? denial = null;
        _writer
            .Setup(writer =>
                writer.WriteDeniedAsync(
                    It.IsAny<ValidatedAuditEvent>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(
                (ValidatedAuditEvent denied, CancellationToken _) =>
                {
                    _events.Add("deny");
                    denial = denied.Draft;
                }
            )
            .Returns(Task.CompletedTask);
        var command = new AuditedCommand(Guid.NewGuid());

        var result = await Run(
            command,
            () => Result<int>.Failure(ApplicationErrors.Concurrency(denialReason: "stale_revision"))
        );

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        _events.ShouldBe(["begin", "handle", "rollback", "dispose", "clear", "deny"]);
        denial.ShouldNotBeNull();
        denial.Actor.Id.ShouldBe(Actor.Id);
        denial.ResourceId.ShouldBe(command.UserId);
        denial.ReasonCode.ShouldBe("stale_revision");
    }

    [Test]
    public async Task OwnAccountRejectionShouldNameTheActorAsTheResource()
    {
        AuditEventDraft? denial = null;
        _writer
            .Setup(writer =>
                writer.WriteDeniedAsync(
                    It.IsAny<ValidatedAuditEvent>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback((ValidatedAuditEvent denied, CancellationToken _) => denial = denied.Draft)
            .Returns(Task.CompletedTask);
        var userId = Guid.NewGuid();
        _currentAccess.SetUser(userId);

        await Run(
            new OwnAccountCommand(),
            () => Result<int>.Failure(ApplicationErrors.Concurrency(denialReason: "stale_revision"))
        );

        denial!.ResourceId.ShouldBe(userId);
    }

    [Test]
    public async Task ReasonedRejectionOfAnUnauditedCommandShouldFailLoudly()
    {
        await Should.ThrowAsync<InvalidOperationException>(() =>
            Run(
                new Command(),
                () =>
                    Result<int>.Failure(
                        ApplicationErrors.Concurrency(denialReason: "stale_revision")
                    )
            )
        );
        _writer.Verify(
            writer =>
                writer.WriteDeniedAsync(
                    It.IsAny<ValidatedAuditEvent>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task FilesShouldBeDeletedForTheOutcomeOnly(bool succeed)
    {
        var result = await Run(
            new Command(),
            () =>
            {
                _pendingFiles.AfterCommit("released");
                _pendingFiles.AfterRollback("written");
                return succeed
                    ? Result<int>.Success(1)
                    : Result<int>.Failure(ApplicationErrors.Validation("name", "Required."));
            }
        );

        result.IsSuccess.ShouldBe(succeed);
        _events[^1].ShouldBe(succeed ? "delete released" : "delete written");
    }

    [Test]
    public async Task OtherRequestsShouldRunWithoutATransaction()
    {
        var behaviour = new TransactionBehaviour<string, Result<int>>(
            _context.Object,
            _classifier.Object,
            Recorder(),
            _files.Object,
            _pendingFiles
        );

        (
            await behaviour.Handle("query", _ => Task.FromResult(Result<int>.Success(1)), default)
        ).Value.ShouldBe(1);
        _events.ShouldBeEmpty();
    }

    private Task<Result<int>> Run<TRequest>(TRequest command, Func<Result<int>> handle)
        where TRequest : notnull =>
        new TransactionBehaviour<TRequest, Result<int>>(
            _context.Object,
            _classifier.Object,
            Recorder(),
            _files.Object,
            _pendingFiles
        ).Handle(
            command,
            _ =>
            {
                _events.Add("handle");
                return Task.FromResult(handle());
            },
            default
        );

    private Func<CancellationToken, Task> Record(string step) =>
        _ =>
        {
            _events.Add(step);
            return Task.CompletedTask;
        };

    private static readonly AuditActorSnapshot Actor = new(
        AuditActorKind.User,
        Guid.NewGuid(),
        [],
        []
    );

    private AuditRecorder Recorder()
    {
        var catalog = new AuditCatalog(
            [new UserAuditDefinitions()],
            AuditVisibilityRequirement.Owner,
            [typeof(AuditedCommand), typeof(OwnAccountCommand)]
        );
        return new(
            catalog,
            _writer.Object,
            _currentAccess,
            new AuditScope(catalog),
            NullLogger<AuditRecorder>.Instance
        );
    }

    [Audited(AuditAction.UpdateUserProfile)]
    [Authorize(Capabilities.AccessUsersManage)]
    private sealed record AuditedCommand(Guid UserId, string Reason = "Correction")
        : ITransactionalRequest;

    [Audited(AuditAction.ChangeUserPassword, ResourceIsActor = true)]
    private sealed record OwnAccountCommand : ITransactionalRequest;

    private sealed record Command(
        IReadOnlyDictionary<string, Func<ApplicationError>>? Constraints = null
    ) : ITransactionalRequest
    {
        public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
            Constraints ?? new Dictionary<string, Func<ApplicationError>>();
    }
}
