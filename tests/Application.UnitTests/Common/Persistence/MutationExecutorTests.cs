using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users.Auditing;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Persistence;

public sealed class MutationExecutorTests
{
    [Test]
    public async Task SuccessfulStateShouldBeProjectedOnlyAfterSaveCommitAndDisposal()
    {
        var probe = new Probe();
        var result = await probe.Executor.ExecuteAsync(probe.Execution(), probe.Token);

        result.Value.ShouldBe(17);
        probe.Events.ShouldBe(["begin", "work", "save", "commit", "dispose", "project"]);
        probe.Context.Verify(context => context.ClearTracking(), Times.Never);
        probe.Audit.VerifyNoOtherCalls();
    }

    [Test]
    public async Task CompletionWithoutPayloadShouldUseTheSameLifecycle()
    {
        var probe = new Probe();
        var execution = new MutationExecution<int, Result>(
            MutationProfile.Properties,
            (_, _) => Task.FromResult(Result<int>.Success(1)),
            _ => Result.Success()
        );

        (await probe.Executor.ExecuteAsync(execution, probe.Token)).IsSuccess.ShouldBeTrue();
        probe.Events.ShouldBe(["begin", "save", "commit", "dispose"]);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RejectionShouldStopFinalSaveCommitAndCleanUpIntermediateWork(
        bool intermediateSave
    )
    {
        var probe = new Probe();
        var error = ApplicationErrors.Validation("Name", "Required.");
        var execution = probe.Execution(
            work: async (_, token) =>
            {
                if (intermediateSave)
                {
                    await probe.Context.Object.SaveChangesAsync(token);
                }
                return Result<State>.Failure(error);
            }
        );

        var result = await probe.Executor.ExecuteAsync(execution, probe.Token);

        result.Error.ShouldBeSameAs(error);
        probe.Events.ShouldBe(
            intermediateSave
                ? ["begin", "work", "save", "rollback", "dispose", "clear"]
                : ["begin", "work", "rollback", "dispose", "clear"]
        );
        probe.Audit.VerifyNoOtherCalls();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ExplicitStaleRevisionShouldWriteOneDenialUsingCapturedContextAfterCleanup(
        bool useRequestMetadata
    )
    {
        var probe = new Probe();
        var captured = useRequestMetadata
            ? probe.AuditContext with
            {
                ResourceId = null,
                PropertyId = null,
            }
            : probe.AuditContext;
        var execution = probe.DeniedExecution(
            (attempt, _) =>
            {
                if (useRequestMetadata)
                {
                    var request = new Mock<IAuditedRequest>();
                    request.SetupGet(value => value.AuditOperation).Returns(captured.Operation);
                    request
                        .SetupGet(value => value.AuditWorkflowReference)
                        .Returns(captured.WorkflowReference);
                    request.SetupGet(value => value.AuditResourceId).Returns(Guid.NewGuid());
                    request.SetupGet(value => value.AuditPropertyId).Returns(Guid.NewGuid());
                    MutationAudit.Capture(attempt, request.Object, captured.Actor, null, null);
                }
                else
                {
                    MutationAudit.Capture(
                        attempt,
                        captured.Operation,
                        captured.Actor,
                        captured.ResourceId,
                        captured.PropertyId,
                        captured.WorkflowReference
                    );
                }
                return Task.FromResult(
                    attempt.RejectStaleRevision<State>(AuditReasonCode.UserConcurrencyConflict)
                );
            }
        );

        var result = await probe.Executor.ExecuteAsync(execution, probe.Token);

        AssertConflict(result, AuditReasonCode.UserConcurrencyConflict);
        probe.Events.ShouldBe([
            "begin",
            "work",
            "rollback",
            "dispose",
            "clear",
            "prepare",
            "denial",
        ]);
        var draft = probe.Denials.Single();
        draft.Actor.ShouldBeSameAs(captured.Actor);
        draft.ResourceId.ShouldBe(captured.ResourceId);
        draft.PropertyId.ShouldBe(captured.PropertyId);
        draft.WorkflowReference.ShouldBe(captured.WorkflowReference);
        draft.Changes.ShouldBeEmpty();
        draft.BusinessReason.ShouldBeNull();
    }

    [Test]
    public async Task RequiredDenialWithoutCapturedContextShouldFailAfterCleanup()
    {
        var probe = new Probe();
        var execution = new MutationExecution<State, Result<int>>(
            MutationProfile.Users,
            (attempt, _) =>
                Task.FromResult(
                    attempt.RejectStaleRevision<State>(AuditReasonCode.UserConcurrencyConflict)
                ),
            _ => Result<int>.Success(1)
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };

        await Should.ThrowAsync<InvalidOperationException>(() =>
            probe.Executor.ExecuteAsync(execution, probe.Token)
        );

        probe.Events.ShouldBe(["begin", "rollback", "dispose", "clear"]);
        probe.Audit.VerifyNoOtherCalls();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ConcurrencyWithoutTheTypedStaleRejectionShouldBeNeutral(
        bool unusedStaleMarker
    )
    {
        var probe = new Probe();
        var execution = probe.Execution(
            work: (attempt, _) =>
            {
                if (unusedStaleMarker)
                {
                    attempt.RejectStaleRevision<State>(AuditReasonCode.UserConcurrencyConflict);
                }
                return Task.FromResult(
                    Result<State>.Failure(
                        ApplicationErrors.Concurrency(
                            "Provider-specific message.",
                            "secret-version",
                            AuditReasonCode.UserConcurrencyConflict
                        )
                    )
                );
            }
        );

        AssertConflict(await probe.Executor.ExecuteAsync(execution, probe.Token));
        probe.Audit.VerifyNoOtherCalls();
        probe.Classifier.VerifyNoOtherCalls();
    }

    [TestCase(MutationProfile.Properties, false, 1)]
    [TestCase(MutationProfile.Properties, true, 1)]
    [TestCase(MutationProfile.Users, false, 3)]
    [TestCase(MutationProfile.Users, true, 3)]
    [TestCase(MutationProfile.Access, false, 3)]
    [TestCase(MutationProfile.Access, true, 3)]
    public async Task TransientExhaustionShouldRespectTheProfileAndNeverWriteDenial(
        MutationProfile profile,
        bool deadlock,
        int count
    )
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Synthetic transient failure.");
        probe.Transient(failure, deadlock);
        var execution = probe.Execution(profile, (_, _) => throw failure);

        AssertConflict(await probe.Executor.ExecuteAsync(execution, probe.Token));
        probe.Attempts.Select(attempt => attempt.Number).ShouldBe(Enumerable.Range(1, count));
        probe.Transactions.Count.ShouldBe(count);
        probe.Events.Count(item => item == "rollback").ShouldBe(count);
        probe.Events.Count(item => item == "dispose").ShouldBe(count);
        probe.Events.Count(item => item == "clear").ShouldBe(count);
        probe.Events.ShouldNotContain("save");
        probe.Audit.VerifyNoOtherCalls();
    }

    [Test]
    public async Task RollbackFaultAfterAFailedAttemptShouldKeepTheOriginalFailure()
    {
        var probe = new Probe();
        var original = new InvalidOperationException("Serialization failure.");
        probe.Transient(original);
        probe.FailOnce("rollback", new InvalidOperationException("Connection already broken."));

        // The rollback fault is dropped; the original failure is still classified as a conflict.
        AssertConflict(
            await probe.Executor.ExecuteAsync(
                probe.Execution(work: (_, _) => throw original),
                probe.Token
            )
        );
    }

    [TestCase("work")]
    [TestCase("save")]
    [TestCase("commit")]
    public async Task RetryShouldRebuildAttemptStateAndProjectOnlyTheSuccessfulAttempt(string phase)
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Synthetic serialization failure.");
        probe.Transient(failure);
        probe.FailOnce(phase, failure);
        var execution = probe.Execution(
            work: (attempt, _) =>
            {
                attempt.AuditContext.ShouldBeNull();
                attempt.AuditContext = probe.AuditContext;
                var state = new State();
                probe.States.Add(state);
                probe.SavedState = state;
                return Task.FromResult(Result<State>.Success(state));
            }
        );

        var result = await probe.Executor.ExecuteAsync(execution, probe.Token);

        result.Value.ShouldBe(17);
        probe.Attempts.Count.ShouldBe(2);
        probe.Attempts[0].ShouldNotBeSameAs(probe.Attempts[1]);
        probe.States.Distinct().Count().ShouldBe(phase == "work" ? 1 : 2);
        probe.Attempts[0].AuditContext.ShouldBe(phase == "work" ? null : probe.AuditContext);
        probe.Events.Count(item => item == "project").ShouldBe(1);
        probe.Events.Count(item => item == "clear").ShouldBe(1);
        probe.Events.IndexOf("clear").ShouldBeLessThan(probe.Events.LastIndexOf("begin"));
        probe.Audit.VerifyNoOtherCalls();
    }

    [TestCase("work")]
    [TestCase("save")]
    [TestCase("commit")]
    public async Task RawOptimisticConcurrencyShouldNeverRetryOrAudit(string phase)
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Synthetic EF concurrency wrapper.");
        probe
            .Classifier.Setup(classifier => classifier.IsOptimisticConcurrency(failure))
            .Returns(true);
        probe.FailOnce(phase, failure);

        AssertConflict(await probe.Executor.ExecuteAsync(probe.Execution(), probe.Token));
        probe.Transactions.Count.ShouldBe(1);
        probe.Events.ShouldNotContain("project");
        probe.Audit.VerifyNoOtherCalls();
    }

    [TestCase("work")]
    [TestCase("save")]
    [TestCase("commit")]
    public async Task UnknownFailureIncludingAnUncertainCommitShouldEscapeWithoutReplay(
        string phase
    )
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Unknown adapter or uncertain commit failure.");
        probe.FailOnce(phase, failure);

        (
            await Should.ThrowAsync<InvalidOperationException>(() =>
                probe.Executor.ExecuteAsync(probe.Execution(), probe.Token)
            )
        ).ShouldBeSameAs(failure);
        probe.Transactions.Count.ShouldBe(1);
        probe.Events.Count(item => item == "rollback").ShouldBe(1);
        probe.Events.Count(item => item == "dispose").ShouldBe(1);
        probe.Events.Count(item => item == "clear").ShouldBe(1);
        probe.Audit.VerifyNoOtherCalls();
    }

    [Test]
    public async Task KnownConstraintShouldTranslateOnlyAfterCleanupAndWriteOneRequiredDenial()
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Synthetic recognized named constraint.");
        var execution = new MutationExecution<State, Result<int>>(
            MutationProfile.Users,
            (_, _) => throw failure,
            _ => throw new InvalidOperationException("Must not project.")
        )
        {
            TranslateConstraint = exception =>
            {
                exception.ShouldBeSameAs(failure);
                probe.Events.Last().ShouldBe("clear");
                return ApplicationErrors.Duplicate(
                    "Duplicate login.",
                    AuditReasonCode.UserDuplicateLogin
                );
            },
            PrepareDenialAsync = probe.PrepareDenialAsync,
        };

        var result = await probe.Executor.ExecuteAsync(execution, probe.Token);

        result.Error.Kind.ShouldBe(ApplicationErrorKind.Duplicate);
        result.Error.DenialReasonCode.ShouldBe(AuditReasonCode.UserDuplicateLogin);
        probe.Transactions.Count.ShouldBe(1);
        probe.Denials.Count.ShouldBe(1);
        probe.Events.ShouldNotContain("save");
    }

    [Test]
    public async Task UnknownConstraintAndInvalidTranslationShouldNotBecomeBusinessRejections()
    {
        foreach (var wrongKind in new[] { false, true })
        {
            var probe = new Probe();
            var failure = new InvalidOperationException("Unrecognized constraint.");
            var execution = new MutationExecution<State, Result<int>>(
                MutationProfile.Access,
                (_, _) => throw failure,
                _ => Result<int>.Success(1)
            )
            {
                TranslateConstraint = _ => wrongKind ? ApplicationErrors.Forbidden() : null,
            };

            var actual = await Should.ThrowAsync<InvalidOperationException>(() =>
                probe.Executor.ExecuteAsync(execution, probe.Token)
            );
            if (!wrongKind)
            {
                actual.ShouldBeSameAs(failure);
            }
            probe.Transactions.Count.ShouldBe(1);
            probe.Audit.VerifyNoOtherCalls();
        }
    }

    [TestCase("rollback")]
    [TestCase("dispose")]
    [TestCase("clear")]
    public async Task CleanupFaultShouldEscapeWithoutClassificationAndStillAttemptRemainingCleanup(
        string phase
    )
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Cleanup failure.");
        probe.FailOnce(phase, failure);
        probe.Transient(failure);
        var execution = probe.Execution(
            work: (_, _) => Task.FromResult(Result<State>.Failure(ApplicationErrors.Forbidden()))
        );

        (
            await Should.ThrowAsync<InvalidOperationException>(() =>
                probe.Executor.ExecuteAsync(execution, probe.Token)
            )
        ).ShouldBeSameAs(failure);
        probe.Events.ShouldBe(["begin", "work", "rollback", "dispose", "clear"]);
        probe.Classifier.VerifyNoOtherCalls();
        probe.Audit.VerifyNoOtherCalls();
    }

    [TestCase("prepare")]
    [TestCase("denial")]
    public async Task DenialFaultShouldEscapeWithoutClassificationOrReplay(string phase)
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Independent denial failure.");
        probe.FailOnce(phase, failure);
        probe.Transient(failure);

        (
            await Should.ThrowAsync<InvalidOperationException>(() =>
                probe.Executor.ExecuteAsync(probe.DeniedExecution(), probe.Token)
            )
        ).ShouldBeSameAs(failure);
        probe.Transactions.Count.ShouldBe(1);
        probe.Events.Count(item => item == "clear").ShouldBe(1);
        probe.Classifier.VerifyNoOtherCalls();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RequiredDenialShouldNotBeSilentlyOmittedOrHaveItsReasonChanged(
        bool mismatched
    )
    {
        var probe = new Probe();
        var execution = new MutationExecution<State, Result<int>>(
            MutationProfile.Users,
            (attempt, _) =>
                Task.FromResult(
                    attempt.RejectStaleRevision<State>(AuditReasonCode.UserConcurrencyConflict)
                ),
            _ => Result<int>.Success(1)
        )
        {
            PrepareDenialAsync = mismatched
                ? (_, _, _) =>
                    Task.FromResult<AuditEventDraft?>(
                        probe.Draft(AuditReasonCode.MissingCapability)
                    )
                : null,
        };

        await Should.ThrowAsync<InvalidOperationException>(() =>
            probe.Executor.ExecuteAsync(execution, probe.Token)
        );
        probe.Transactions.Count.ShouldBe(1);
        probe.Audit.VerifyNoOtherCalls();
    }

    [Test]
    public async Task AuditContractFaultShouldRemainExceptionalEvenIfAClassifierWouldRecognizeIt()
    {
        var probe = new Probe();
        var failure = new AuditContractViolationException(AuditContractViolationKind.Fields);
        probe.Transient(failure);

        (
            await Should.ThrowAsync<AuditContractViolationException>(() =>
                probe.Executor.ExecuteAsync(
                    probe.Execution(work: (_, _) => throw failure),
                    probe.Token
                )
            )
        ).ShouldBeSameAs(failure);
        probe.Transactions.Count.ShouldBe(1);
        probe.Classifier.VerifyNoOtherCalls();
    }

    [TestCase("work")]
    [TestCase("save")]
    [TestCase("commit")]
    public async Task CancellationShouldRollBackWithANonCanceledTokenAndNeverRetry(string phase)
    {
        var probe = new Probe();
        using var source = new CancellationTokenSource();
        probe.Token = source.Token;
        var cancellation = new OperationCanceledException(source.Token);
        probe.FailOnce(phase, cancellation, source.Cancel);

        var operation = probe.Executor.ExecuteAsync(probe.Execution(), source.Token);
        try
        {
            await operation;
            Assert.Fail("The mutation should have been canceled.");
        }
        catch (OperationCanceledException exception)
        {
            exception.CancellationToken.ShouldBe(source.Token);
        }
        operation.IsCanceled.ShouldBeTrue();
        probe.Events.Count(item => item == "rollback").ShouldBe(1);
        probe.Events.Count(item => item == "dispose").ShouldBe(1);
        probe.Events.Count(item => item == "clear").ShouldBe(1);
        probe.Classifier.VerifyNoOtherCalls();
        probe.Audit.VerifyNoOtherCalls();
    }

    [Test]
    public async Task CancellationBeforeExecutionShouldNotBeginATransaction()
    {
        var probe = new Probe();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            probe.Executor.ExecuteAsync(probe.Execution(), new CancellationToken(canceled: true))
        );
        probe.Events.ShouldBeEmpty();
    }

    [Test]
    public async Task CancellationAfterSuccessfulWorkShouldNotSaveOrCommit()
    {
        var probe = new Probe();
        using var source = new CancellationTokenSource();
        probe.Token = source.Token;
        var execution = probe.Execution(
            work: (_, _) =>
            {
                source.Cancel();
                return Task.FromResult(Result<State>.Success(new State()));
            }
        );

        await Should.ThrowAsync<OperationCanceledException>(() =>
            probe.Executor.ExecuteAsync(execution, source.Token)
        );
        probe.Events.ShouldBe(["begin", "work", "rollback", "dispose", "clear"]);
    }

    [Test]
    public async Task CancellationAfterCommitShouldNotTurnASuccessIntoARejection()
    {
        var probe = new Probe();
        using var source = new CancellationTokenSource();
        probe.Token = source.Token;
        probe
            .Context.Setup(context => context.BeginSerializableTransactionAsync(source.Token))
            .Returns(() =>
            {
                var transaction = new Mock<IApplicationTransaction>(MockBehavior.Strict);
                transaction
                    .Setup(item => item.CommitAsync(source.Token))
                    .Callback(source.Cancel)
                    .Returns(Task.CompletedTask);
                transaction.Setup(item => item.DisposeAsync()).Returns(ValueTask.CompletedTask);
                probe.Transactions.Add(transaction);
                return Task.FromResult(transaction.Object);
            });

        (await probe.Executor.ExecuteAsync(probe.Execution(), source.Token)).Value.ShouldBe(17);
        probe
            .Transactions.Single()
            .Verify(item => item.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        probe.Context.Verify(context => context.ClearTracking(), Times.Never);
        probe.Audit.VerifyNoOtherCalls();
    }

    [Test]
    public async Task CancellationOnRejectionShouldCompleteCleanupWithoutWritingDenial()
    {
        var probe = new Probe();
        using var source = new CancellationTokenSource();
        probe.Token = source.Token;
        var execution = probe.DeniedExecution(
            (attempt, _) =>
            {
                source.Cancel();
                return Task.FromResult(
                    attempt.RejectStaleRevision<State>(AuditReasonCode.UserConcurrencyConflict)
                );
            }
        );

        await Should.ThrowAsync<OperationCanceledException>(() =>
            probe.Executor.ExecuteAsync(execution, source.Token)
        );
        probe.Events.ShouldBe(["begin", "work", "rollback", "dispose", "clear"]);
        probe.Audit.VerifyNoOtherCalls();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PostCommitFaultOrFailedProjectionShouldNeverReplayOrRollbackCommittedWork(
        bool failedResult
    )
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Projection failure.");
        probe.Transient(failure);
        var execution = new MutationExecution<State, Result<int>>(
            MutationProfile.Users,
            (_, _) => Task.FromResult(Result<State>.Success(new State())),
            _ => failedResult ? Result<int>.Failure(ApplicationErrors.Forbidden()) : throw failure
        );

        var actual = await Should.ThrowAsync<InvalidOperationException>(() =>
            probe.Executor.ExecuteAsync(execution, probe.Token)
        );
        if (!failedResult)
        {
            actual.ShouldBeSameAs(failure);
        }
        probe.Events.ShouldBe(["begin", "save", "commit", "dispose"]);
        probe.Classifier.VerifyNoOtherCalls();
        probe.Audit.VerifyNoOtherCalls();
    }

    [Test]
    public async Task BeginFailureShouldEscapeAndReleaseTheExecutorForAnotherOperation()
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Begin failure.");
        probe.FailOnce("begin", failure);
        (
            await Should.ThrowAsync<InvalidOperationException>(() =>
                probe.Executor.ExecuteAsync(probe.Execution(), probe.Token)
            )
        ).ShouldBeSameAs(failure);
        probe.Transactions.ShouldBeEmpty();
        (
            await probe.Executor.ExecuteAsync(probe.Execution(), probe.Token)
        ).IsSuccess.ShouldBeTrue();
        probe.Transactions.Count.ShouldBe(1);
    }

    [Test]
    public async Task NestedExecutionShouldNotAcquireAnotherTransactionAndShouldReleaseTheGuard()
    {
        var probe = new Probe();
        var execution = probe.Execution(
            work: async (_, token) =>
            {
                await probe.Executor.ExecuteAsync(probe.Execution(), token);
                return Result<State>.Success(new State());
            }
        );

        await Should.ThrowAsync<InvalidOperationException>(() =>
            probe.Executor.ExecuteAsync(execution, probe.Token)
        );
        probe.Transactions.Count.ShouldBe(1);
        probe.Events.ShouldBe(["begin", "work", "rollback", "dispose", "clear"]);
        (
            await probe.Executor.ExecuteAsync(probe.Execution(), probe.Token)
        ).IsSuccess.ShouldBeTrue();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ClassificationOrTranslationFaultShouldEscapeAfterCleanupWithoutReplay(
        bool translation
    )
    {
        var probe = new Probe();
        var original = new InvalidOperationException("Original persistence failure.");
        var failure = new InvalidOperationException("Failure classification fault.");
        if (!translation)
        {
            probe
                .Classifier.Setup(classifier => classifier.IsOptimisticConcurrency(original))
                .Throws(failure);
        }
        var execution = new MutationExecution<State, Result<int>>(
            MutationProfile.Access,
            (_, _) => throw original,
            _ => Result<int>.Success(1)
        )
        {
            TranslateConstraint = _ => throw failure,
        };

        (
            await Should.ThrowAsync<InvalidOperationException>(() =>
                probe.Executor.ExecuteAsync(execution, probe.Token)
            )
        ).ShouldBeSameAs(failure);
        probe.Events.ShouldBe(["begin", "rollback", "dispose", "clear"]);
        probe.Audit.VerifyNoOtherCalls();
    }

    [Test]
    public async Task DisposalFaultAfterCommitShouldNotRollbackClassifyOrReplay()
    {
        var probe = new Probe();
        var failure = new InvalidOperationException("Committed transaction disposal failure.");
        probe.FailOnce("dispose", failure);
        probe.Transient(failure);

        (
            await Should.ThrowAsync<InvalidOperationException>(() =>
                probe.Executor.ExecuteAsync(probe.Execution(), probe.Token)
            )
        ).ShouldBeSameAs(failure);
        probe.Events.ShouldBe(["begin", "work", "save", "commit", "dispose"]);
        probe.Classifier.VerifyNoOtherCalls();
        probe.Audit.VerifyNoOtherCalls();
    }

    private static void AssertConflict(Result<int> result, string? reason = null)
    {
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        result.Error.SafeMessage.ShouldBe("The resource changed concurrently. Reload and retry.");
        result.Error.CurrentVersion.ShouldBeNull();
        result.Error.DenialReasonCode.ShouldBe(reason);
    }

    private sealed class State
    {
        public int Version { get; set; }
    }

    private sealed class Probe
    {
        private string? _failurePhase;
        private Exception? _failure;
        private Action? _beforeFailure;

        public List<string> Events { get; } = [];
        public List<MutationAttempt> Attempts { get; } = [];
        public List<State> States { get; } = [];
        public List<Mock<IApplicationTransaction>> Transactions { get; } = [];
        public List<AuditEventDraft> Denials { get; } = [];
        public CancellationToken Token { get; set; } = new(canceled: false);
        public State? SavedState { get; set; }
        public Mock<IApplicationDbContext> Context { get; } = new(MockBehavior.Strict);
        public Mock<IDatabaseExceptionClassifier> Classifier { get; } = new(MockBehavior.Strict);
        public Mock<IAuditService> Audit { get; } = new(MockBehavior.Strict);
        public MutationExecutor Executor { get; }
        public MutationAuditContext AuditContext { get; } =
            new(
                UserAuditDefinitions.For(AuditAction.UpdateUserProfile),
                new AuditActorSnapshot(AuditActorKind.User, Guid.NewGuid(), [], []),
                Guid.NewGuid(),
                null,
                "stable-workflow"
            );

        public Probe()
        {
            Classifier
                .Setup(classifier => classifier.IsOptimisticConcurrency(It.IsAny<Exception>()))
                .Returns(false);
            Classifier
                .Setup(classifier => classifier.IsSerializationFailure(It.IsAny<Exception>()))
                .Returns(false);
            Classifier
                .Setup(classifier => classifier.IsDeadlock(It.IsAny<Exception>()))
                .Returns(false);
            Context
                .Setup(context =>
                    context.BeginSerializableTransactionAsync(It.IsAny<CancellationToken>())
                )
                .Returns(
                    (CancellationToken token) =>
                    {
                        token.ShouldBe(Token);
                        Step("begin");
                        var transaction = new Mock<IApplicationTransaction>(MockBehavior.Strict);
                        transaction
                            .Setup(item => item.CommitAsync(It.IsAny<CancellationToken>()))
                            .Returns(
                                (CancellationToken commitToken) =>
                                {
                                    commitToken.ShouldBe(Token);
                                    Step("commit");
                                    return Task.CompletedTask;
                                }
                            );
                        transaction
                            .Setup(item => item.RollbackAsync(It.IsAny<CancellationToken>()))
                            .Returns(
                                (CancellationToken cleanupToken) =>
                                {
                                    cleanupToken.ShouldBe(CancellationToken.None);
                                    Step("rollback");
                                    return Task.CompletedTask;
                                }
                            );
                        transaction
                            .Setup(item => item.DisposeAsync())
                            .Returns(() =>
                            {
                                Step("dispose");
                                return ValueTask.CompletedTask;
                            });
                        Transactions.Add(transaction);
                        return Task.FromResult(transaction.Object);
                    }
                );
            Context
                .Setup(context => context.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(
                    (CancellationToken token) =>
                    {
                        token.ShouldBe(Token);
                        Step("save");
                        if (SavedState is not null)
                        {
                            SavedState.Version = 17;
                        }
                        return Task.FromResult(1);
                    }
                );
            Context.Setup(context => context.ClearTracking()).Callback(() => Step("clear"));
            Audit
                .Setup(audit =>
                    audit.WriteDeniedAsync(
                        It.IsAny<AuditEventDraft>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .Returns(
                    (AuditEventDraft draft, CancellationToken token) =>
                    {
                        token.ShouldBe(Token);
                        Step("denial");
                        Denials.Add(draft);
                        return Task.CompletedTask;
                    }
                );
            Executor = new MutationExecutor(Context.Object, Classifier.Object, Audit.Object);
        }

        public MutationExecution<State, Result<int>> Execution(
            MutationProfile profile = MutationProfile.Users,
            Func<MutationAttempt, CancellationToken, Task<Result<State>>>? work = null
        ) =>
            new(
                profile,
                (attempt, token) =>
                {
                    Attempts.Add(attempt);
                    Step("work");
                    if (work is not null)
                    {
                        return work(attempt, token);
                    }
                    SavedState = new State();
                    return Task.FromResult(Result<State>.Success(SavedState));
                },
                state =>
                {
                    Step("project");
                    return Result<int>.Success(state.Version);
                }
            );

        public MutationExecution<State, Result<int>> DeniedExecution(
            Func<MutationAttempt, CancellationToken, Task<Result<State>>>? work = null
        )
        {
            var inner = Execution(
                work: work
                    ?? (
                        (attempt, _) =>
                            Task.FromResult(
                                attempt.RejectStaleRevision<State>(
                                    AuditReasonCode.UserConcurrencyConflict
                                )
                            )
                    )
            );
            return new(inner.Profile, inner.ExecuteAsync, inner.Complete)
            {
                PrepareDenialAsync = PrepareDenialAsync,
            };
        }

        public Task<AuditEventDraft?> PrepareDenialAsync(
            MutationAttempt attempt,
            ApplicationError error,
            CancellationToken token
        )
        {
            token.ShouldBe(Token);
            Step("prepare");
            attempt.AuditContext ??= AuditContext;
            return MutationAudit.PrepareDenialAsync(attempt, error, token);
        }

        public AuditEventDraft Draft(string reason) =>
            AuditEventFactory.Denied(
                AuditContext.Operation,
                AuditContext.Actor,
                AuditContext.ResourceId,
                AuditContext.PropertyId,
                reason,
                AuditContext.WorkflowReference
            );

        public void Transient(Exception failure, bool deadlock = false)
        {
            if (deadlock)
            {
                Classifier.Setup(classifier => classifier.IsDeadlock(failure)).Returns(true);
            }
            else
            {
                Classifier
                    .Setup(classifier => classifier.IsSerializationFailure(failure))
                    .Returns(true);
            }
        }

        public void FailOnce(string phase, Exception failure, Action? beforeFailure = null)
        {
            _failurePhase = phase;
            _failure = failure;
            _beforeFailure = beforeFailure;
        }

        private void Step(string phase)
        {
            Events.Add(phase);
            if (_failurePhase == phase)
            {
                _failurePhase = null;
                _beforeFailure?.Invoke();
                throw _failure!;
            }
        }
    }
}
