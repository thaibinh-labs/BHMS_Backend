using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Users;

// The transaction, its rollback and the denial audit belong to TransactionBehaviour; these tests
// cover the account rules and the reason code each rejection carries.
public sealed class UserAccountHandlerTests
{
    private Mock<IUserAccountStore> _store = null!;

    private Mock<IIdentityService> _identity = null!;

    private Mock<IAccessReader> _access = null!;

    private Mock<IAccessStore> _accessStore = null!;

    private Mock<IAuditService> _audit = null!;

    private CurrentAccess _currentAccess = null!;

    private Dictionary<Guid, UserAccountSnapshot> _accounts = null!;

    private Guid _actorId;

    private UserAccountSnapshot _target = null!;

    [SetUp]
    public void SetUp()
    {
        _actorId = Guid.NewGuid();
        _target = Account(Guid.NewGuid());
        _accounts = new() { [_actorId] = Account(_actorId), [_target.Id] = _target };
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
        _currentAccess = new CurrentAccess();
        _currentAccess.SetUser(_actorId);
        _currentAccess.SetAuditActor(
            new AuditActorSnapshot(
                AuditActorKind.User,
                _actorId,
                [],
                [Capabilities.AccessUsersManage]
            )
        );
    }

    [Test]
    public async Task SelfStatusChangeShouldBeRejectedAsSelfAssignment()
    {
        var failure = await StatusHandler()
            .Handle(
                new(_actorId, _accounts[_actorId].AccessVersion, false, "Self"),
                CancellationToken.None
            );
        failure.Error.Kind.ShouldBe(ApplicationErrorKind.Forbidden);
        failure.Error.DenialReasonCode.ShouldBe(AuditReasonCode.SelfAssignment);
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
        failure.Error.DenialReasonCode.ShouldBe(AuditReasonCode.LastActiveOwner);
    }

    [Test]
    public async Task StaffReactivationShouldRequireReadableMembershipIndependentOfAccountStatus()
    {
        _target = _target with { IsActive = false };
        _accounts[_target.Id] = _target;
        var failure = await StatusHandler()
            .Handle(new(_target.Id, _target.AccessVersion, true, "Return"), CancellationToken.None);
        failure.Error.Kind.ShouldBe(ApplicationErrorKind.Lifecycle);
        failure.Error.DenialReasonCode.ShouldBe(AuditReasonCode.InvalidAssignment);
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
        failure.Error.DenialReasonCode.ShouldBe(AuditReasonCode.UserConcurrencyConflict);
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
        await PasswordHandler()
            .Handle(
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
    }

    [Test]
    public async Task DeactivatedAccountShouldNotChangeItsOwnPassword()
    {
        _accounts[_actorId] = _accounts[_actorId] with { IsActive = false };
        (
            await PasswordHandler()
                .Handle(
                    new(_accounts[_actorId].AccessVersion, "current", "new"),
                    CancellationToken.None
                )
        ).Error.Kind.ShouldBe(ApplicationErrorKind.Unauthenticated);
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
    }

    [Test]
    public async Task WrongPasswordShouldCarryTheCredentialReasonWithoutStagingSuccess()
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
        var failure = await PasswordHandler()
            .Handle(new(_accounts[_actorId].AccessVersion, "wrong", "new"), CancellationToken.None);
        failure.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        failure.Error.DenialReasonCode.ShouldBe(AuditReasonCode.UserCredentialRejected);
        _audit.Verify(audit => audit.StageSucceeded(It.IsAny<AuditEventDraft>()), Times.Never);
    }

    [Test]
    public async Task OnboardingShouldTrimOnlyProfileFields()
    {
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
                    account.LoginIdentifier.ShouldBe("person@example.com");
                    account.DisplayName.ShouldBe("Nguyễn Bình");
                    _accounts[account.Id] = Account(account.Id) with { IsActive = false };
                }
            )
            .ReturnsAsync(Result.Success());
        var handler = new CreateUserAccountCommandHandler(
            _identity.Object,
            _store.Object,
            _accessStore.Object,
            _access.Object,
            new AccessOnboarding(_accessStore.Object, new AccessAssignments(_accessStore.Object)),
            _audit.Object,
            TimeProvider.System,
            _currentAccess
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
        _identity.Verify(
            identity =>
                identity.CreateInactiveUserAsync(
                    It.IsAny<NewIdentityAccount>(),
                    " password ",
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Test]
    public async Task FailedStoreUpdateShouldStopBeforeCredentialWriteAndSuccessAudit()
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
        result.Error.DenialReasonCode.ShouldBe(AuditReasonCode.UserConcurrencyConflict);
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
    }

    private UpdateUserAccountCommandHandler UpdateHandler() =>
        new(_store.Object, _accessStore.Object, _audit.Object, TimeProvider.System, _currentAccess);

    private SetUserAccountStatusCommandHandler StatusHandler() =>
        new(
            _identity.Object,
            _store.Object,
            _accessStore.Object,
            _access.Object,
            _audit.Object,
            TimeProvider.System,
            _currentAccess
        );

    private ChangeOwnPasswordCommandHandler PasswordHandler() =>
        new(_identity.Object, _store.Object, _audit.Object, TimeProvider.System, _currentAccess);

    private static UserAccountSnapshot Account(Guid id) =>
        new(id, "person@example.com", "Person", true, Guid.NewGuid(), null, null, null, null);
}
