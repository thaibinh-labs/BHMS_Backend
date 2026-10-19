using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

internal static class ResultTestAssertions
{
    internal static T ShouldSucceed<T>(this Result<T> result)
    {
        result.IsSuccess.ShouldBeTrue(
            result.IsFailure ? $"Unexpected rejection: {result.Error.Kind}." : null
        );
        return result.Value;
    }

    internal static void ShouldSucceed(this Result result) =>
        result.IsSuccess.ShouldBeTrue(
            result.IsFailure ? $"Unexpected rejection: {result.Error.Kind}." : null
        );
}
