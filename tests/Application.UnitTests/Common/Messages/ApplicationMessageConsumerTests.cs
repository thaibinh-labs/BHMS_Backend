using System.Globalization;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Commands.UpdateProperty;
using BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;
using BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;
using BHMS_Backend.Application.Users;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Messages;

public sealed class ApplicationMessageConsumerTests
{
    [Test]
    public void SameValidatorsShouldRetainFailureSignaturesAcrossLanguages()
    {
        var previous = CultureInfo.CurrentUICulture;
        var room = new CreateRoomCommandValidator();
        var audit = new GetAuditEventsQueryValidator();
        var property = new UpdatePropertyCommandValidator();
        try
        {
            (string, string)[]? signature = null;
            foreach (var language in new[] { "en", "vi", "en" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                var failures = room.Validate(
                        new CreateRoomCommand(
                            Guid.Empty,
                            Guid.Empty,
                            null,
                            "",
                            "",
                            -1,
                            -1,
                            0,
                            "invalid"
                        )
                    )
                    .Errors.Concat(
                        audit
                            .Validate(
                                new GetAuditEventsQuery(Limit: 0, Cursor: new string('c', 8193))
                            )
                            .Errors
                    )
                    .Concat(
                        property
                            .Validate(
                                new UpdatePropertyCommand(Guid.NewGuid(), null!, null, null, 0)
                            )
                            .Errors
                    );
                var current = failures
                    .Select(failure => (failure.PropertyName, failure.ErrorCode))
                    .ToArray();
                if (signature is null)
                {
                    signature = current;
                }
                else
                {
                    current.ShouldBe(signature);
                }
                failures.ShouldAllBe(failure => !string.IsNullOrWhiteSpace(failure.ErrorMessage));
            }

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("vi");
            room.Validate(
                    new CreateRoomCommand(
                        Guid.NewGuid(),
                        null,
                        Guid.NewGuid(),
                        "R",
                        "Studio",
                        null,
                        0,
                        1,
                        "available"
                    )
                )
                .Errors.Select(failure => (failure.PropertyName, failure.ErrorMessage))
                .ShouldBe([("FloorId", "Chọn đầy đủ tòa nhà và tầng, hoặc để trống cả hai.")]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [TestCase("en")]
    public void PropertyValidatorsShouldPreserveEveryCustomFailureAndPascalCaseKey(string culture)
    {
        var update = new UpdatePropertyCommandValidator();
        var lifecycle = new SetPropertyStatusCommandValidator();
        WithCulture(
            culture,
            () =>
            {
                update
                    .Validate(
                        new UpdatePropertyCommand(
                            Guid.NewGuid(),
                            null!,
                            new string('A', 501) + "\n",
                            new string('D', 2001) + "\n",
                            1
                        )
                    )
                    .Errors.Select(error => (error.PropertyName, error.ErrorMessage))
                    .ShouldBe([
                        ("Name", "Name is required and must be within the field limit."),
                        ("Name", "Name cannot contain control characters."),
                        ("Address", "Address must be within the field limit."),
                        ("Address", "Address cannot contain control characters."),
                        ("Description", "Description must be within the field limit."),
                        ("Description", "Description cannot contain control characters."),
                    ]);
                lifecycle
                    .Validate(new SetPropertyStatusCommand(Guid.NewGuid(), false, " \n ", 1))
                    .Errors.Select(error => (error.PropertyName, error.ErrorMessage))
                    .ShouldBe([
                        ("Reason", "Reason is required and must not exceed 500 characters."),
                        ("Reason", "Reason cannot contain control characters."),
                    ]);
            }
        );
    }

    [TestCase("en")]
    public void RoomValidatorsShouldPreserveTheFloorSelectionFieldAndMessage(string culture)
    {
        var create = new CreateRoomCommandValidator();
        var update = new UpdateRoomCommandValidator();
        WithCulture(
            culture,
            () =>
            {
                var creation = create.Validate(
                    new CreateRoomCommand(
                        Guid.NewGuid(),
                        null,
                        Guid.NewGuid(),
                        "R-01",
                        "Studio",
                        null,
                        0,
                        1,
                        "available"
                    )
                );
                var editing = update.Validate(
                    new UpdateRoomCommand(
                        Guid.NewGuid(),
                        Guid.NewGuid(),
                        "Studio",
                        null,
                        0,
                        1,
                        null,
                        Guid.NewGuid(),
                        1
                    )
                );
                foreach (var result in new[] { creation, editing })
                {
                    result
                        .Errors.Select(error => (error.PropertyName, error.ErrorMessage))
                        .ShouldBe([("FloorId", "Select both a Building and Floor, or neither.")]);
                }
            }
        );
    }

    [TestCase("en")]
    public void UserValidatorsShouldPreserveLimitsNestedKeysAndIndependentErrors(string culture)
    {
        var create = new CreateUserAccountCommandValidator();
        var update = new UpdateUserAccountCommandValidator();
        WithCulture(
            culture,
            () =>
            {
                update
                    .Validate(
                        new UpdateUserAccountCommand(
                            Guid.NewGuid(),
                            Guid.NewGuid(),
                            "bad\nname",
                            new string('R', 501)
                        )
                    )
                    .Errors.Select(error => (error.PropertyName, error.ErrorMessage))
                    .ShouldBe([
                        (
                            "displayName",
                            "A value of at most 200 characters without control characters is required."
                        ),
                        (
                            "reason",
                            "A value of at most 500 characters without control characters is required."
                        ),
                    ]);
                create
                    .Validate(
                        new CreateUserAccountCommand(
                            new UserProfile("not-an-email", "Name"),
                            new InitialCredentials("password"),
                            new InitialUserAccess(false, [null!]),
                            "Reason"
                        )
                    )
                    .Errors.Select(error => (error.PropertyName, error.ErrorMessage))
                    .ShouldBe([
                        ("profile.loginIdentifier", "A valid email login identifier is required."),
                        (
                            "access.assignments",
                            "Each assignment and its extra capabilities are required."
                        ),
                    ]);
            }
        );
    }

    [TestCase("en")]
    public void AuditAndPagingValidatorsShouldPreserveTheirExistingFieldKeys(string culture)
    {
        var audit = new GetAuditEventsQueryValidator();
        var paging = new PageRequestValidator<PageRequest>();
        WithCulture(
            culture,
            () =>
            {
                var now = new DateTimeOffset(2026, 10, 23, 0, 0, 0, TimeSpan.Zero);
                audit
                    .Validate(new GetAuditEventsQuery(FromUtc: now))
                    .Errors.Select(error => (error.PropertyName, error.ErrorMessage))
                    .ShouldBe([("FromUtc", "Both date boundaries must be supplied together.")]);
                audit
                    .Validate(new GetAuditEventsQuery(FromUtc: now, ToUtc: now))
                    .Errors.Select(error => (error.PropertyName, error.ErrorMessage))
                    .ShouldBe([("ToUtc", "The end must be later than the start.")]);
                paging
                    .Validate(new PageRequest(int.MaxValue, 100))
                    .Errors.Select(error => (error.PropertyName, error.ErrorMessage))
                    .ShouldBe([("Page", "The requested page offset exceeds the supported range.")]);
            }
        );
    }

    [TestCase("en")]
    public void AccessShapeRulesShouldRetainCallerKeysMessagesAndNullAuditDefaults(string culture)
    {
        WithCulture(
            culture,
            () =>
            {
                var missing = AccessInputRules.Capabilities(null, "customField").Error;
                missing.FieldErrors.Keys.ShouldBe(["customField"]);
                missing.FieldErrors["customField"].ShouldBe(["This field is required."]);
                missing.DenialReasonCode.ShouldBeNull();
                var entry = AccessInputRules.Capabilities([null!], "extraCapabilities").Error;
                entry.FieldErrors["extraCapabilities"].ShouldBe(["Each capability is required."]);
                entry.DenialReasonCode.ShouldBeNull();
                var duplicate = AccessInputRules
                    .Capabilities(["property.read", "property.read"])
                    .Error;
                duplicate.FieldErrors["capabilities"].ShouldBe(["Capabilities must be unique."]);
                duplicate.DenialReasonCode.ShouldBeNull();
                var assignment = new PropertyAccessAssignment(Guid.NewGuid(), Guid.NewGuid(), []);
                var assignments = AccessInputRules
                    .Assignments([assignment, assignment], "access.assignments")
                    .Error;
                assignments
                    .FieldErrors["access.assignments"]
                    .ShouldBe(["Property assignments must be unique."]);
                assignments.DenialReasonCode.ShouldBeNull();
            }
        );
    }

    private static void WithCulture(string culture, Action assertions)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            assertions();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
