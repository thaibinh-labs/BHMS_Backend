using BHMS_Backend.Application.Common.Results;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Results;

public sealed class ResultTests
{
    [Test]
    public void SuccessfulResultsShouldHaveNoErrorAndRetainTheirValue()
    {
        var completion = Result.Success();
        completion.IsSuccess.ShouldBeTrue();
        completion.IsFailure.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => _ = completion.Error);

        var result = Result<int>.Success(0);
        result.IsSuccess.ShouldBeTrue();
        result.IsFailure.ShouldBeFalse();
        result.Value.ShouldBe(0);
        Should.Throw<InvalidOperationException>(() => _ = result.Error);
    }

    [Test]
    public void FailedResultsShouldRetainTheirErrorAndNeverExposeAValue()
    {
        var error = new ApplicationError(
            ApplicationErrorKind.NotFound,
            "The resource was not found."
        );
        var completion = Result.Failure(error);
        completion.IsFailure.ShouldBeTrue();
        completion.IsSuccess.ShouldBeFalse();
        completion.Error.ShouldBeSameAs(error);

        var result = Result<string>.Failure(error);
        result.IsFailure.ShouldBeTrue();
        result.IsSuccess.ShouldBeFalse();
        result.Error.ShouldBeSameAs(error);
        Should.Throw<InvalidOperationException>(() => _ = result.Value);
    }

    [Test]
    public void NullPayloadOrErrorShouldNotCreateAResult()
    {
        Should.Throw<ArgumentNullException>(() => Result<string>.Success(null!));
        Should.Throw<ArgumentNullException>(() => Result.Failure(null!));
        Should.Throw<ArgumentNullException>(() => Result<string>.Failure(null!));
    }

    [Test]
    public void ValidationErrorsShouldDefensivelyCopyDictionaryAndMessages()
    {
        string[] messages = ["Required."];
        var fields = new Dictionary<string, string[]> { ["Name"] = messages };
        var error = new ApplicationError(ApplicationErrorKind.Validation, fieldErrors: fields);
        messages[0] = "Changed.";
        fields["Name"] = ["Replaced."];
        fields["Other"] = ["Added."];

        error.FieldErrors.Keys.ShouldBe(["Name"]);
        error.FieldErrors["Name"].ShouldBe(["Required."]);
        Should.Throw<NotSupportedException>(() =>
            ((IList<string>)error.FieldErrors["Name"])[0] = "Mutated."
        );
    }

    [Test]
    public void ErrorMetadataShouldRejectIncompatibleKindsAndInvalidValues()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            new ApplicationError((ApplicationErrorKind)99)
        );
        Should.Throw<ArgumentException>(() =>
            new ApplicationError(ApplicationErrorKind.Forbidden, " ")
        );
        Should.Throw<ArgumentException>(() =>
            new ApplicationError(ApplicationErrorKind.Duplicate, currentVersion: "17")
        );
        Should.Throw<ArgumentException>(() =>
            new ApplicationError(ApplicationErrorKind.Concurrency, currentVersion: " ")
        );
        Should.Throw<ArgumentException>(() =>
            new ApplicationError(ApplicationErrorKind.Forbidden, denialReasonCode: " ")
        );
        Should.Throw<ArgumentException>(() =>
            new ApplicationError(
                ApplicationErrorKind.NotFound,
                fieldErrors: new Dictionary<string, string[]>()
            )
        );
        Should.Throw<ArgumentException>(() =>
            new ApplicationError(
                ApplicationErrorKind.Validation,
                fieldErrors: new Dictionary<string, string[]> { [" "] = ["Required."] }
            )
        );
        Should.Throw<ArgumentException>(() =>
            new ApplicationError(
                ApplicationErrorKind.Validation,
                fieldErrors: new Dictionary<string, string[]> { ["Name"] = [" "] }
            )
        );
        Should.Throw<ArgumentNullException>(() =>
            new ApplicationError(
                ApplicationErrorKind.Validation,
                fieldErrors: new Dictionary<string, string[]> { ["Name"] = null! }
            )
        );
    }

    [Test]
    public void ErrorShouldRetainExplicitMetadataWithoutInferringAnAuditReason()
    {
        var error = new ApplicationError(
            ApplicationErrorKind.Concurrency,
            "Reload.",
            currentVersion: "17",
            denialReasonCode: "identity.concurrency_conflict"
        );
        error.Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        error.SafeMessage.ShouldBe("Reload.");
        error.CurrentVersion.ShouldBe("17");
        error.DenialReasonCode.ShouldBe("identity.concurrency_conflict");
        error.FieldErrors.ShouldBeEmpty();
        new ApplicationError(ApplicationErrorKind.Forbidden).DenialReasonCode.ShouldBeNull();
    }
}
