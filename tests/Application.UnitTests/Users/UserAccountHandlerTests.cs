using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Application.Users.Auditing;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Users;

public sealed class UserAccountHandlerTests
{
    private Mock<IUser> _user = null!;

    private Mock<IUserAccountStore> _store = null!;

    private Mock<IIdentityService> _identity = null!;

    private Mock<IAccessReader> _access = null!;

    private Mock<IAccessStore> _accessStore = null!;

    private Mock<IAuditService> _audit = null!;

    private Mock<IApplicationDbContext> _context = null!;

    private Mock<IDatabaseExceptionClassifier> _database = null!;

    private UserAccountMutationRunner _mutations = null!;

    private Dictionary<Guid, UserAccountSnapshot> _accounts = null!;

    private List<Mock<IApplicationTransaction>> _transactions = null!;

    private Guid _actorId;

    private UserAccountSnapshot _target = null!;

    [SetUp]
    public void SetUp()
    {
        _actorId = Guid.NewGuid();
        _target = Account(Guid.NewGuid());
        _accounts = new() { [_actorId] = Account(_actorId), [_target.Id] = _target };
        _transactions = [];
        _user = new();
        _user.SetupGet(user => user.Id).Returns(_actorId);
        _store = new();
        _store
            .Setup(store => store.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(
                (Guid id, CancellationToken _) => Task.FromResult(_accounts.GetValueOrDefault(id))
            );
        _store
            .Setup(store =>
                store.UpdateAsync(
                    It.IsAny<UserAccountSnapshot>(),
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(
                (UserAccountSnapshot account, Guid _, CancellationToken _) =>
                    _accounts[account.Id] = account
            )
            .ReturnsAsync(Result.Success());
        _identity = new();
        _identity.SetReturnsDefault(Task.FromResult(Result.Success()));
        _access = new();
        _access.SetReturnsDefault(Task.FromResult(Result.Success()));
        _access
            .Setup(access =>
                access.GetAccessSnapshotAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                new AuditActorSnapshot(
                    AuditActorKind.User,
                    _actorId,
                    [],
                    [Capabilities.AccessUsersManage]
                )
            );
        _access
            .Setup(access =>
                access.HasGlobalPropertyAccessAsync(_actorId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(true);
        _accessStore = new();
        _accessStore
            .Setup(store =>
                store.GetUserAccessAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .Returns(
                (Guid id, CancellationToken _) =>
                    Task.FromResult<UserAccessDto?>(
                        new UserAccessDto(id, _accounts[id].AccessVersion, true, [])
                    )
            );
        _audit = new();
        _context = new();
        _context
            .Setup(context =>
                context.BeginSerializableTransactionAsync(It.IsAny<CancellationToken>())
            )
            .Returns(() =>
            {
                var transaction = new Mock<IApplicationTransaction>();
                _transactions.Add(transaction);

                return Task.FromResult(transaction.Object);
            });
        _database = new();
        _mutations = new(
            _store.Object,
            _access.Object,
            _database.Object,
            new MutationExecutor(_context.Object, _database.Object, _audit.Object)
        );
    }

    [Test]
    public async Task AccountMutationShouldRecheckProtectedOwnerInsideTheTransaction()
    {
        _access
            .Setup(access =>
                access.HasGlobalPropertyAccessAsync(_actorId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(false);
        (
            await UpdateHandler()
                .Handle(
                    new(_target.Id, _target.AccessVersion, "Changed", "Correction"),
                    CancellationToken.None
                )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        VerifyDenied(AuditReasonCode.GlobalPropertyScopeRequired);
        _store.Verify(
            store =>
                store.UpdateAsync(
                    It.IsAny<UserAccountSnapshot>(),
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Test]
    public async Task SelfStatusChangeShouldBeRejectedAndAuditedAsSelfAssignment()
    {
        (
            await StatusHandler()
                .Handle(
                    new(_actorId, _accounts[_actorId].AccessVersion, false, "Self"),
                    CancellationToken.None
                )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        VerifyDenied(AuditReasonCode.SelfAssignment);
    }

    [Test]
    public async Task LastOwnerDeactivationShouldBeRejectedWithItsOwnReason()
    {
        _access
            .Setup(access =>
                access.HasProtectedOwnerAssignmentAsync(_target.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(true);
        _access
            .Setup(access => access.CountActiveOwnersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        var failure = await StatusHandler()
            .Handle(
                new(_target.Id, _target.AccessVersion, false, "Departure"),
                CancellationToken.None
            );
        failure.Error.Kind.ShouldBe(ApplicationErrorKind.Lifecycle);
        VerifyDenied(AuditReasonCode.LastActiveOwner);
    }

    [Test]
    public async Task StaffReactivationShouldRequireReadableMembershipIndependentOfAccountStatus()
    {
        _target = _target with { IsActive = false };
        _accounts[_target.Id] = _target;
        (
            await StatusHandler()
                .Handle(
                    new(_target.Id, _target.AccessVersion, true, "Return"),
                    CancellationToken.None
                )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Lifecycle);
        VerifyDenied(AuditReasonCode.InvalidAssignment);
        _access
            .Setup(access =>
                access.HasReadableMembershipAsync(_target.Id, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(true);
        (
            await StatusHandler()
                .Handle(
                    new(_target.Id, _target.AccessVersion, true, "Return"),
                    CancellationToken.None
                )
        ).Value.IsActive.ShouldBeTrue();
        _identity.Verify(identity =>
            identity.InvalidateSessionsAsync(_target.Id, It.IsAny<CancellationToken>())
        );
    }

    [Test]
    public async Task StaleRevisionShouldConflictEvenForAStatusNoOp()
    {
        var failure = await StatusHandler()
            .Handle(new(_target.Id, Guid.NewGuid(), true, "No-op"), CancellationToken.None);
        failure.Error.CurrentVersion.ShouldBeNull();
        VerifyDenied(AuditReasonCode.UserConcurrencyConflict);
        _audit.Verify(audit => audit.StageSucceeded(It.IsAny<AuditEventDraft>()), Times.Never);
    }

    [Test]
    public async Task CurrentStatusNoOpShouldNotRotateRevisionOrStageSuccess()
    {
        var result = await StatusHandler()
            .Handle(new(_target.Id, _target.AccessVersion, true, "No-op"), CancellationToken.None);
        result.Value.AccessVersion.ShouldBe(_target.AccessVersion);
        _audit.Verify(audit => audit.StageSucceeded(It.IsAny<AuditEventDraft>()), Times.Never);
        _identity.Verify(
            identity =>
                identity.InvalidateSessionsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Test]
    public async Task ProfileUpdateShouldTrimTheNameRotateRevisionAndPreserveSessions()
    {
        var result = await UpdateHandler()
            .Handle(
                new(_target.Id, _target.AccessVersion, " Nguyễn Bình ", " Correction "),
                CancellationToken.None
            );
        result.Value.DisplayName.ShouldBe("Nguyễn Bình");
        result.Value.AccessVersion.ShouldNotBe(_target.AccessVersion);
        _identity.Verify(
            identity =>
                identity.InvalidateSessionsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
        _audit.Verify(audit =>
            audit.StageSucceeded(
                It.Is<AuditEventDraft>(draft =>
                    draft.BusinessReason == "Correction"
                    && draft.Changes.Single().After == "Changed"
                )
            )
        );
    }

    [Test]
    public async Task SelfPasswordChangeShouldUseTheActorAndPreservePasswordWhitespace()
    {
        var handler = PasswordHandler();
        await handler.Handle(
            new(_accounts[_actorId].AccessVersion, " current ", " new "),
            CancellationToken.None
        );
        _identity.Verify(
            identity =>
                identity.ChangePasswordAsync(
                    _actorId,
                    " current ",
                    " new ",
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _user.SetupGet(user => user.Id).Returns((Guid?)null);
        (
            await handler.Handle(new(Guid.NewGuid(), "current", "new"), CancellationToken.None)
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Unauthenticated);
    }

    [Test]
    public async Task WrongPasswordShouldRollbackBeforeWritingAnAccurateDeniedEvent()
    {
        _identity
            .Setup(identity =>
                identity.ChangePasswordAsync(
                    _actorId,
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                Result.Failure(
                    ApplicationErrors.Validation(
                        new Dictionary<string, string[]>
                        {
                            ["currentPassword"] = ["Invalid password."],
                        },
                        AuditReasonCode.UserCredentialRejected
                    )
                )
            );
        _audit
            .Setup(audit =>
                audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), It.IsAny<CancellationToken>())
            )
            .Callback(() =>
                _transactions
                    .Single()
                    .Verify(transaction => transaction.DisposeAsync(), Times.AtLeastOnce)
            )
            .Returns(Task.CompletedTask);
        (
            await PasswordHandler()
                .Handle(
                    new(_accounts[_actorId].AccessVersion, "wrong", "new"),
                    CancellationToken.None
                )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        VerifyDenied(AuditReasonCode.UserCredentialRejected);
        _transactions
            .Single()
            .Verify(transaction => transaction.RollbackAsync(It.IsAny<CancellationToken>()));
        _audit.Verify(audit => audit.StageSucceeded(It.IsAny<AuditEventDraft>()), Times.Never);
    }

    [Test]
    public async Task ExhaustedDatabaseRetriesShouldClearTrackingAndNeverAuditADenial()
    {
        var retry = new InvalidOperationException("Synthetic serialization failure");
        _database.Setup(database => database.IsSerializationFailure(retry)).Returns(true);
        var result = await _mutations.RunAsync<Result>(
            _actorId,
            _target.Id,
            UserAuditDefinitions.For(AuditAction.UpdateUserProfile),
            false,
            _ => throw retry,
            CancellationToken.None
        );
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        result.Error.CurrentVersion.ShouldBeNull();
        result.Error.DenialReasonCode.ShouldBeNull();
        _transactions.Count.ShouldBe(3);
        _context.Verify(context => context.ClearTracking(), Times.Exactly(3));
        _audit.Verify(
            audit =>
                audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Test]
    public async Task OnboardingRetryShouldKeepOneGeneratedIdentityAndTrimOnlyProfileFields()
    {
        var retry = new InvalidOperationException("Synthetic deadlock");
        _database.Setup(database => database.IsDeadlock(retry)).Returns(true);
        _context
            .SetupSequence(context => context.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(retry)
            .ReturnsAsync(1);
        var createdIds = new List<Guid>();
        _identity
            .Setup(identity =>
                identity.CreateInactiveUserAsync(
                    It.IsAny<NewIdentityAccount>(),
                    " password ",
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(
                (NewIdentityAccount account, string _, CancellationToken _) =>
                {
                    createdIds.Add(account.Id);
                    account.LoginIdentifier.ShouldBe("person@example.com");
                    account.DisplayName.ShouldBe("Nguyễn Bình");
                    _accounts[account.Id] = Account(account.Id) with { IsActive = false };
                }
            )
            .ReturnsAsync(Result.Success());
        var executor = new MutationExecutor(_context.Object, _database.Object, _audit.Object);
        var handler = new CreateUserAccountCommandHandler(
            _user.Object,
            _identity.Object,
            _store.Object,
            _accessStore.Object,
            _access.Object,
            new AccessOnboarding(
                _accessStore.Object,
                new AccessAssignments(_accessStore.Object, _access.Object),
                new AccessMutationRunner(_access.Object, _audit.Object, _database.Object, executor)
            ),
            _audit.Object,
            TimeProvider.System,
            _mutations
        );
        await handler.Handle(
            new(
                new(" person@example.com ", " Nguyễn Bình "),
                new(" password "),
                new(true, []),
                "Onboarding"
            ),
            CancellationToken.None
        );
        createdIds.Count.ShouldBe(2);
        createdIds.Distinct().Count().ShouldBe(1);
        _context.Verify(context => context.ClearTracking(), Times.Once);
    }

    [Test]
    public async Task RawConcurrencyShouldStopAfterOneAttemptWithoutDenialOrVersion()
    {
        var failure = new DbUpdateConcurrencyException("Synthetic provider conflict.");
        _database.Setup(database => database.IsOptimisticConcurrency(failure)).Returns(true);
        _context
            .Setup(context => context.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(failure);

        var result = await _mutations.RunAsync(
            _actorId,
            _target.Id,
            UserAuditDefinitions.For(AuditAction.UpdateUserProfile),
            false,
            _ => Task.FromResult(Result.Success()),
            CancellationToken.None
        );

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        result.Error.CurrentVersion.ShouldBeNull();
        result.Error.DenialReasonCode.ShouldBeNull();
        _transactions.Count.ShouldBe(1);
        _context.Verify(context => context.ClearTracking(), Times.Once);
        _access.Verify(
            access => access.GetAccessSnapshotAsync(_actorId, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _audit.Verify(
            audit =>
                audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Test]
    public async Task ReturnedTechnicalConcurrencyShouldNotBePromotedToABusinessDenial()
    {
        var result = await _mutations.RunAsync(
            _actorId,
            _target.Id,
            UserAuditDefinitions.For(AuditAction.UpdateUserProfile),
            false,
            _ =>
                Task.FromResult(
                    Result.Failure(ApplicationErrors.Concurrency("Provider conflict."))
                ),
            CancellationToken.None
        );

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        result.Error.DenialReasonCode.ShouldBeNull();
        result.Error.CurrentVersion.ShouldBeNull();
        _transactions.Count.ShouldBe(1);
        _context.Verify(
            context => context.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never
        );
        _audit.Verify(
            audit =>
                audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Test]
    public async Task RetriedAttemptsShouldReacquireLocksAndReauthorizeTheActor()
    {
        var failure = new InvalidOperationException("Synthetic deadlock.");
        _database.Setup(database => database.IsDeadlock(failure)).Returns(true);
        var result = await _mutations.RunAsync<Result>(
            _actorId,
            _target.Id,
            UserAuditDefinitions.For(AuditAction.UpdateUserProfile),
            false,
            _ => throw failure,
            CancellationToken.None
        );

        result.Error.DenialReasonCode.ShouldBeNull();
        _store.Verify(
            store =>
                store.LockAsync(
                    It.Is<IEnumerable<Guid>>(ids =>
                        ids.SequenceEqual(new[] { _actorId, _target.Id })
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Exactly(3)
        );
        _access.Verify(
            access => access.GetAccessSnapshotAsync(_actorId, It.IsAny<CancellationToken>()),
            Times.Exactly(3)
        );
        _access.Verify(
            access => access.HasGlobalPropertyAccessAsync(_actorId, It.IsAny<CancellationToken>()),
            Times.Exactly(3)
        );
        _context.Verify(context => context.ClearTracking(), Times.Exactly(3));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ReturnedFailureShouldNeverSaveOrCommitAndAuditOnlyItsExplicitReason(
        bool needsDenial
    )
    {
        var error = new ApplicationError(
            ApplicationErrorKind.Validation,
            fieldErrors: new Dictionary<string, string[]> { ["newPassword"] = ["Rejected."] },
            denialReasonCode: needsDenial ? AuditReasonCode.UserIdentityRejected : null
        );
        var result = await _mutations.RunAsync(
            _actorId,
            _target.Id,
            UserAuditDefinitions.For(AuditAction.UpdateUserProfile),
            false,
            _ => Task.FromResult(Result.Failure(error)),
            CancellationToken.None
        );
        result.Error.ShouldBeSameAs(error);
        _context.Verify(
            context => context.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never
        );
        _transactions
            .Single()
            .Verify(
                transaction => transaction.CommitAsync(It.IsAny<CancellationToken>()),
                Times.Never
            );
        _transactions
            .Single()
            .Verify(
                transaction => transaction.RollbackAsync(It.IsAny<CancellationToken>()),
                Times.Once
            );
        _context.Verify(context => context.ClearTracking(), Times.Once);
        _audit.Verify(
            audit =>
                audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), It.IsAny<CancellationToken>()),
            needsDenial ? Times.Once() : Times.Never()
        );
        if (needsDenial)
        {
            VerifyDenied(AuditReasonCode.UserIdentityRejected);
        }
    }

    [Test]
    public async Task DeniedAuditFailureShouldPropagateWithoutRetryOrReclassification()
    {
        var failure = new InvalidOperationException("Independent audit failed.");
        _database.Setup(database => database.IsSerializationFailure(failure)).Returns(true);
        _audit
            .Setup(audit =>
                audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), It.IsAny<CancellationToken>())
            )
            .ThrowsAsync(failure);
        var actual = await Should.ThrowAsync<InvalidOperationException>(() =>
            _mutations.RunAsync(
                _actorId,
                _target.Id,
                UserAuditDefinitions.For(AuditAction.UpdateUserProfile),
                false,
                _ => Task.FromResult(Result.Failure(UserAccountErrors.DuplicateLogin())),
                CancellationToken.None
            )
        );
        actual.ShouldBeSameAs(failure);
        _transactions.Count.ShouldBe(1);
        _database.Verify(
            database => database.IsSerializationFailure(It.IsAny<Exception>()),
            Times.Never
        );
        _context.Verify(
            context => context.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Test]
    public async Task CancellationShouldRollbackAndPropagateWithoutDeniedAudit()
    {
        using var source = new CancellationTokenSource();
        var failure = new OperationCanceledException(source.Token);
        var pending = _mutations.RunAsync<Result>(
            _actorId,
            _target.Id,
            UserAuditDefinitions.For(AuditAction.UpdateUserProfile),
            false,
            _ => throw failure,
            source.Token
        );
        try
        {
            await pending;
            Assert.Fail("Cancellation must propagate.");
        }
        catch (OperationCanceledException exception)
        {
            exception.CancellationToken.ShouldBe(source.Token);
        }
        pending.IsCanceled.ShouldBeTrue();
        _transactions.Count.ShouldBe(1);
        _transactions
            .Single()
            .Verify(transaction => transaction.RollbackAsync(CancellationToken.None), Times.Once);
        _context.Verify(context => context.ClearTracking(), Times.Once);
        _audit.Verify(
            audit =>
                audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Test]
    public async Task FailedStoreUpdateShouldStopBeforeCredentialWriteSuccessAuditAndCommit()
    {
        _store
            .Setup(store =>
                store.UpdateAsync(
                    It.IsAny<UserAccountSnapshot>(),
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(Result.Failure(UserAccountErrors.Concurrency()));
        var result = await PasswordHandler()
            .Handle(
                new(_accounts[_actorId].AccessVersion, "current", "new"),
                CancellationToken.None
            );
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        VerifyDenied(AuditReasonCode.UserConcurrencyConflict);
        _identity.Verify(
            identity =>
                identity.ChangePasswordAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
        _audit.Verify(audit => audit.StageSucceeded(It.IsAny<AuditEventDraft>()), Times.Never);
        _context.Verify(
            context => context.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    private UpdateUserAccountCommandHandler UpdateHandler() =>
        new(
            _user.Object,
            _store.Object,
            _accessStore.Object,
            _audit.Object,
            TimeProvider.System,
            _mutations
        );

    private SetUserAccountStatusCommandHandler StatusHandler() =>
        new(
            _user.Object,
            _identity.Object,
            _store.Object,
            _accessStore.Object,
            _access.Object,
            _audit.Object,
            TimeProvider.System,
            _mutations
        );

    private ChangeOwnPasswordCommandHandler PasswordHandler() =>
        new(
            _user.Object,
            _identity.Object,
            _store.Object,
            _audit.Object,
            TimeProvider.System,
            _mutations
        );

    private void VerifyDenied(string reasonCode)
    {
        _audit.Verify(audit =>
            audit.WriteDeniedAsync(
                It.Is<AuditEventDraft>(draft => draft.ReasonCode == reasonCode),
                It.IsAny<CancellationToken>()
            )
        );
    }

    private static UserAccountSnapshot Account(Guid id) =>
        new(id, "person@example.com", "Person", true, Guid.NewGuid(), null, null, null, null);
}
