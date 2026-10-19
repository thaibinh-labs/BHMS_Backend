using BHMS_Backend.Application.Common.Behaviours;
using BHMS_Backend.Application.Common.Results;
using FluentValidation;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Behaviours;

public sealed class ValidationBehaviourTests
{
    [Test]
    public async Task FieldRejectionsShouldPreserveCasingAndDistinctMessagesWithoutCallingTheHandler()
    {
        var validator = new InlineValidator<Input>();
        validator
            .RuleFor(value => value.Name)
            .Custom(
                (_, context) =>
                {
                    context.AddFailure("Name", "Required.");
                    context.AddFailure("Name", "Required.");
                    context.AddFailure("Name", "Invalid.");
                    context.AddFailure("name", "Different key.");
                }
            );
        var called = false;
        var result = await new ValidationBehaviour<Input, Result>([validator]).Handle(
            new(""),
            _ =>
            {
                called = true;
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None
        );
        result.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        result.Error.DenialReasonCode.ShouldBeNull();
        result.Error.FieldErrors["Name"].ShouldBe(["Required.", "Invalid."]);
        result.Error.FieldErrors["name"].ShouldBe(["Different key."]);
        called.ShouldBeFalse();
    }

    [Test]
    public async Task SuccessfulValidationShouldForwardTheOriginalCancellationToken()
    {
        using var source = new CancellationTokenSource();
        var result = await new ValidationBehaviour<Input, Result>([]).Handle(
            new("valid"),
            token =>
            {
                token.ShouldBe(source.Token);
                return Task.FromResult(Result.Success());
            },
            source.Token
        );
        result.IsSuccess.ShouldBeTrue();
    }

    [Test]
    public async Task ValidatorCancellationShouldPropagateWithoutCallingTheHandler()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var validator = new InlineValidator<Input>();
        validator
            .RuleFor(value => value.Name)
            .MustAsync((_, token) => Task.FromCanceled<bool>(token));
        var called = false;
        try
        {
            await new ValidationBehaviour<Input, Result>([validator]).Handle(
                new("value"),
                _ =>
                {
                    called = true;
                    return Task.FromResult(Result.Success());
                },
                source.Token
            );
            Assert.Fail("Cancellation must propagate.");
        }
        catch (OperationCanceledException exception)
        {
            exception.CancellationToken.ShouldBe(source.Token);
        }
        called.ShouldBeFalse();
    }

    public sealed record Input(string Name);
}
