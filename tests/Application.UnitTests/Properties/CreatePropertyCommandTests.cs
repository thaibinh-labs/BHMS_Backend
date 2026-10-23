using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Properties;

public class CreatePropertyCommandTests
{
    [Test]
    public void CommandShouldRequirePropertyCreateAndExposeSafeAuditMetadata()
    {
        var attribute = typeof(CreatePropertyCommand)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Single();
        var command = new CreatePropertyCommand("P-01", "Name", null, null);

        attribute.Capability.ShouldBe(Capabilities.PropertyCreate);
        command.AuditAction.ShouldBe(AuditAction.CreateProperty);
        command.AuditResourceType.ShouldBe(AuditResourceType.Property);
        command.AuditResourceId.ShouldBeNull();
        command.AuditPropertyId.ShouldBeNull();
    }

    [Test]
    public async Task ValidatorShouldAcceptTheLockedCreateShape()
    {
        var validator = new CreatePropertyCommandValidator();

        var result = await validator.ValidateAsync(
            new CreatePropertyCommand(" p-01 ", " Green House ", " Address ", " Description ")
        );

        result.IsValid.ShouldBeTrue();
    }

    [Test]
    public async Task ValidatorShouldRejectMissingInvalidOrOversizedFields()
    {
        var validator = new CreatePropertyCommandValidator();
        var command = new CreatePropertyCommand(
            "P\n01",
            "   ",
            new string('A', Property.AddressMaxLength + 1),
            new string('D', Property.DescriptionMaxLength + 1)
        );

        var result = await validator.ValidateAsync(command);

        result.IsValid.ShouldBeFalse();
        result.Errors.Select(error => error.PropertyName).ShouldContain("code");
        result.Errors.Select(error => error.PropertyName).ShouldContain("name");
        result.Errors.Select(error => error.PropertyName).ShouldContain("address");
        result.Errors.Select(error => error.PropertyName).ShouldContain("description");
        result
            .Errors.Select(error => (error.PropertyName, error.ErrorMessage))
            .ShouldBe([
                ("code", "Code cannot contain control characters."),
                ("name", "Name is required."),
                ("address", "Address must not exceed 500 characters."),
                ("description", "Description must not exceed 2000 characters."),
            ]);
    }

    [Test]
    public async Task ValidatorShouldMeasureLimitsAfterTrimming()
    {
        var validator = new CreatePropertyCommandValidator();
        var result = await validator.ValidateAsync(
            new CreatePropertyCommand(
                $" {new string('P', BusinessCode.MaxLength)} ",
                $" {new string('N', Property.NameMaxLength)} ",
                null,
                null
            )
        );

        result.IsValid.ShouldBeTrue();
    }
}
