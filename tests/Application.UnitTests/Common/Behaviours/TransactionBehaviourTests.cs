using BHMS_Backend.Application.Common.Behaviours;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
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

    [SetUp]
    public void SetUp()
    {
        _events.Clear();
        _context = new Mock<IApplicationDbContext>(MockBehavior.Strict);
        _classifier = new Mock<IDatabaseExceptionClassifier>();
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
    public async Task OtherRequestsShouldRunWithoutATransaction()
    {
        var behaviour = new TransactionBehaviour<string, Result<int>>(
            _context.Object,
            _classifier.Object
        );

        (
            await behaviour.Handle("query", _ => Task.FromResult(Result<int>.Success(1)), default)
        ).Value.ShouldBe(1);
        _events.ShouldBeEmpty();
    }

    private Task<Result<int>> Run(Command command, Func<Result<int>> handle) =>
        new TransactionBehaviour<Command, Result<int>>(_context.Object, _classifier.Object).Handle(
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

    private sealed record Command(
        IReadOnlyDictionary<string, Func<ApplicationError>>? Constraints = null
    ) : ITransactionalRequest
    {
        public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
            Constraints ?? new Dictionary<string, Func<ApplicationError>>();
    }
}
