using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Application.Users.Auditing;
using FluentValidation.Results;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Users;

public sealed class UserAccountHandlerTests
{
    private Mock<IUser> _user = null!;

    private Mock<IUserAccountStore> _store = null!;

    private Mock<IIdentityService> _identity = null!;

    private Mock<IAccessService> _access = null!;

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
        _store.Setup(store => store.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, CancellationToken _) => Task.FromResult(_accounts.GetValueOrDefault(id)));
        _store.Setup(store => store.UpdateAsync(
            It.IsAny<UserAccountSnapshot>(),
            It.IsAny<Guid>(),
            It.IsAny<CancellationToken>()))
            .Callback((
                UserAccountSnapshot account,
                Guid _,
                CancellationToken _) => _accounts[account.Id] = account)
            .Returns(Task.CompletedTask);
        _identity = new();
        _access = new();
        _access.Setup(access => access.GetAccessSnapshotAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuditActorSnapshot(
                AuditActorKind.User,
                _actorId,
                [],
                [Capabilities.AccessUsersManage]));
        _access.Setup(access => access.HasGlobalPropertyAccessAsync(_actorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _access.Setup(access => access.GetUserAccessAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((
                Guid _,
                Guid id,
                CancellationToken _) => Task.FromResult(
                    new UserAccessDocument(
                        id,
                        _accounts[id].AccessVersion,
                        true,
                        [])));
        _audit = new();
        _context = new();
        _context.Setup(context => context.BeginSerializableTransactionAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
        {
            var transaction = new Mock<IApplicationTransaction>();
            _transactions.Add(transaction);

            return Task.FromResult(transaction.Object);
        });
        _database = new();
        _mutations = new(
            _context.Object,
            _store.Object,
            _access.Object,
            _audit.Object,
            _database.Object);
    }

    [Test]
    public async Task AccountMutationShouldRecheckProtectedOwnerInsideTheTransaction()
    {
        _access.Setup(access => access.HasGlobalPropertyAccessAsync(_actorId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        await Should.ThrowAsync<ForbiddenAccessException>(() => UpdateHandler().Handle(
            new(
                _target.Id,
                _target.AccessVersion,
                "Changed",
                "Correction"),
            CancellationToken.None));
        VerifyDenied(AuditReasonCode.GlobalPropertyScopeRequired);
        _store.Verify(
            store => store.UpdateAsync(
                It.IsAny<UserAccountSnapshot>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task SelfStatusChangeShouldBeRejectedAndAuditedAsSelfAssignment()
    {
        await Should.ThrowAsync<ForbiddenAccessException>(() => StatusHandler().Handle(
            new(
                _actorId,
                _accounts[_actorId].AccessVersion,
                false,
                "Self"),
            CancellationToken.None));
        VerifyDenied(AuditReasonCode.SelfAssignment);
    }

    [Test]
    public async Task LastOwnerDeactivationShouldBeRejectedWithItsOwnReason()
    {
        _access.Setup(access => access.HasProtectedOwnerAssignmentAsync(_target.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _access.Setup(access => access.CountActiveOwnersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var failure = await Should.ThrowAsync<ConflictException>(() => StatusHandler().Handle(
            new(
                _target.Id,
                _target.AccessVersion,
                false,
                "Departure"),
            CancellationToken.None));
        failure.Kind.ShouldBe(ConflictKind.Lifecycle);
        VerifyDenied(AuditReasonCode.LastActiveOwner);
    }

    [Test]
    public async Task StaffReactivationShouldRequireReadableMembershipIndependentOfAccountStatus()
    {
        _target = _target with { IsActive = false };
        _accounts[_target.Id] = _target;
        await Should.ThrowAsync<ConflictException>(() => StatusHandler().Handle(
            new(
                _target.Id,
                _target.AccessVersion,
                true,
                "Return"),
            CancellationToken.None));
        VerifyDenied(AuditReasonCode.InvalidAssignment);
        _access.Setup(access => access.HasReadableMembershipAsync(_target.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        (await StatusHandler().Handle(
            new(
                _target.Id,
                _target.AccessVersion,
                true,
                "Return"),
            CancellationToken.None)).IsActive.ShouldBeTrue();
        _identity.Verify(identity => identity.InvalidateSessionsAsync(_target.Id, It.IsAny<CancellationToken>()));
    }

    [Test]
    public async Task StaleRevisionShouldConflictEvenForAStatusNoOp()
    {
        var failure = await Should.ThrowAsync<ConflictException>(() => StatusHandler().Handle(
            new(
                _target.Id,
                Guid.NewGuid(),
                true,
                "No-op"), CancellationToken.None));
        failure.CurrentVersion.ShouldBe(_target.AccessVersion.ToString("D"));
        VerifyDenied(AuditReasonCode.UserConcurrencyConflict);
        _audit.Verify(audit => audit.StageSucceeded(It.IsAny<AuditEventDraft>()), Times.Never);
    }

    [Test]
    public async Task CurrentStatusNoOpShouldNotRotateRevisionOrStageSuccess()
    {
        var result = await StatusHandler().Handle(
            new(
                _target.Id,
                _target.AccessVersion,
                true,
                "No-op"),
            CancellationToken.None);
        result.AccessVersion.ShouldBe(_target.AccessVersion);
        _audit.Verify(audit => audit.StageSucceeded(It.IsAny<AuditEventDraft>()), Times.Never);
        _identity.Verify(
            identity => identity.InvalidateSessionsAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task ProfileUpdateShouldTrimTheNameRotateRevisionAndPreserveSessions()
    {
        var result = await UpdateHandler().Handle(
            new(
                _target.Id,
                _target.AccessVersion,
                " Nguyễn Bình ",
                " Correction "),
            CancellationToken.None);
        result.DisplayName.ShouldBe("Nguyễn Bình");
        result.AccessVersion.ShouldNotBe(_target.AccessVersion);
        _identity.Verify(
            identity => identity.InvalidateSessionsAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _audit.Verify(audit => audit.StageSucceeded(It.Is<AuditEventDraft>(draft =>
            draft.BusinessReason == "Correction" && draft.Changes.Single().After == "Changed")));
    }

    [Test]
    public async Task SelfPasswordChangeShouldUseTheActorAndPreservePasswordWhitespace()
    {
        var handler = PasswordHandler();
        await handler.Handle(
            new(_accounts[_actorId].AccessVersion, " current ", " new "),
            CancellationToken.None);
        _identity.Verify(
            identity => identity.ChangePasswordAsync(
                _actorId,
                " current ",
                " new ",
                It.IsAny<CancellationToken>()),
            Times.Once);
        _user.SetupGet(user => user.Id).Returns((Guid?)null);
        await Should.ThrowAsync<UnauthorizedAccessException>(() => handler.Handle(
            new(Guid.NewGuid(), "current", "new"), CancellationToken.None));
    }

    [Test]
    public async Task WrongPasswordShouldRollbackBeforeWritingAnAccurateDeniedEvent()
    {
        _identity.Setup(identity => identity.ChangePasswordAsync(
            _actorId,
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ValidationException([new ValidationFailure("currentPassword", "Invalid password.")]));
        _audit.Setup(audit => audit.WriteDeniedAsync(It.IsAny<AuditEventDraft>(), It.IsAny<CancellationToken>()))
            .Callback(() => _transactions.Single().Verify(
                transaction => transaction.DisposeAsync(), Times.AtLeastOnce))
            .Returns(Task.CompletedTask);
        await Should.ThrowAsync<ValidationException>(() => PasswordHandler().Handle(
            new(_accounts[_actorId].AccessVersion, "wrong", "new"),
            CancellationToken.None));
        VerifyDenied(AuditReasonCode.UserCredentialRejected);
        _transactions.Single().Verify(transaction => transaction.RollbackAsync(It.IsAny<CancellationToken>()));
        _audit.Verify(audit => audit.StageSucceeded(It.IsAny<AuditEventDraft>()), Times.Never);
    }

    [Test]
    public async Task ExhaustedDatabaseRetriesShouldClearTrackingAndNeverAuditADenial()
    {
        var retry = new InvalidOperationException("Synthetic serialization failure");
        _database.Setup(database => database.IsSerializationFailure(retry)).Returns(true);
        var failure = await Should.ThrowAsync<InvalidOperationException>(() => _mutations.RunAsync<bool>(
            _actorId,
            _target.Id,
            UserAuditDefinitions.For(AuditAction.UpdateUserProfile),
            false,
            _ => throw retry,
            CancellationToken.None));
        failure.ShouldBeSameAs(retry);
        _transactions.Count.ShouldBe(3);
        _store.Verify(store => store.ClearTracking(), Times.Exactly(3));
        _audit.Verify(
            audit => audit.WriteDeniedAsync(
                It.IsAny<AuditEventDraft>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task OnboardingRetryShouldKeepOneGeneratedIdentityAndTrimOnlyProfileFields()
    {
        var retry = new InvalidOperationException("Synthetic deadlock");
        _database.Setup(database => database.IsDeadlock(retry)).Returns(true);
        _context.SetupSequence(context => context.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(retry).ReturnsAsync(1);
        var createdIds = new List<Guid>();
        _identity.Setup(identity => identity.CreateInactiveUserAsync(
            It.IsAny<NewIdentityAccount>(),
            " password ",
            It.IsAny<CancellationToken>()))
            .Callback((
                NewIdentityAccount account,
                string _,
                CancellationToken _) =>
        {
            createdIds.Add(account.Id);
            account.LoginIdentifier.ShouldBe("person@example.com");
            account.DisplayName.ShouldBe("Nguyễn Bình");
            _accounts[account.Id] = Account(account.Id) with { IsActive = false };
        }).Returns(Task.CompletedTask);
        var handler = new CreateUserAccountCommandHandler(
            _user.Object,
            _identity.Object,
            _store.Object,
            _access.Object,
            _audit.Object,
            TimeProvider.System,
            _mutations);
        await handler.Handle(
            new(
                new(" person@example.com ", " Nguyễn Bình "),
                new(" password "),
                new(true, []),
                "Onboarding"),
            CancellationToken.None);
        createdIds.Count.ShouldBe(2);
        createdIds.Distinct().Count().ShouldBe(1);
        _store.Verify(store => store.ClearTracking(), Times.Once);
    }

    private UpdateUserAccountCommandHandler UpdateHandler() => new(
            _user.Object,
            _store.Object,
            _access.Object,
            _audit.Object,
            TimeProvider.System,
            _mutations);

    private SetUserAccountStatusCommandHandler StatusHandler() =>
        new(
            _user.Object,
            _identity.Object,
            _store.Object,
            _access.Object,
            _audit.Object,
            TimeProvider.System,
            _mutations);

    private ChangeOwnPasswordCommandHandler PasswordHandler() => new(
            _user.Object,
            _identity.Object,
            _store.Object,
            _audit.Object,
            TimeProvider.System,
            _mutations);

    private void VerifyDenied(string reasonCode)
    {
        _audit.Verify(audit => audit.WriteDeniedAsync(
            It.Is<AuditEventDraft>(draft => draft.ReasonCode == reasonCode),
            It.IsAny<CancellationToken>()));
    }

    private static UserAccountSnapshot Account(Guid id) => new(
            id,
            "person@example.com",
            "Person",
            true,
            Guid.NewGuid(),
            null,
            null,
            null,
            null);
}
