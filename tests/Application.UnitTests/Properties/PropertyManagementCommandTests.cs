using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Commands.UpdateProperty;
using BHMS_Backend.Application.Properties.Queries.GetProperties;
using BHMS_Backend.Domain.Properties;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Properties;

public sealed class PropertyManagementCommandTests
{
    [Test]
    public void UpdateCommandShouldRequirePropertyManageAndExcludeCode()
    {
        var attribute = typeof(UpdatePropertyCommand)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Single();
        attribute.Capability.ShouldBe(Capabilities.PropertyManage);
        typeof(UpdatePropertyCommand)
            .GetCustomAttributes(typeof(AuditedAttribute), inherit: false)
            .Cast<AuditedAttribute>()
            .Single()
            .Action.ShouldBe(AuditAction.UpdateProperty);
        typeof(UpdatePropertyCommand)
            .GetProperties()
            .Select(property => property.Name)
            .ShouldNotContain("Code");
    }

    [Test]
    public async Task UpdateValidatorShouldRejectInvalidFieldsAndMissingVersion()
    {
        var validator = new UpdatePropertyCommandValidator();
        var result = await validator.ValidateAsync(
            new UpdatePropertyCommand(
                Guid.NewGuid(),
                " ",
                new string('A', Property.AddressMaxLength + 1),
                "Invalid\nDescription",
                0
            )
        );

        result.IsValid.ShouldBeFalse();
        var fields = result.Errors.Select(error => error.PropertyName).ToArray();
        fields.ShouldContain(nameof(UpdatePropertyCommand.Name));
        fields.ShouldContain(nameof(UpdatePropertyCommand.Address));
        fields.ShouldContain(nameof(UpdatePropertyCommand.Description));
        fields.ShouldContain(nameof(UpdatePropertyCommand.Version));
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("invalid\nreason")]
    public async Task LifecycleValidatorShouldRejectInvalidReason(string reason)
    {
        var validator = new SetPropertyStatusCommandValidator();
        var result = await validator.ValidateAsync(
            new SetPropertyStatusCommand(Guid.NewGuid(), Reactivate: false, reason, Version: 1)
        );

        result.IsValid.ShouldBeFalse();
        result
            .Errors.Select(error => error.PropertyName)
            .ShouldContain(nameof(SetPropertyStatusCommand.Reason));
    }

    [Test]
    public async Task LifecycleValidatorShouldRequireVersionAndEnforceReasonLimit()
    {
        var validator = new SetPropertyStatusCommandValidator();
        var result = await validator.ValidateAsync(
            new SetPropertyStatusCommand(
                Guid.NewGuid(),
                Reactivate: true,
                new string('R', 501),
                Version: 0
            )
        );

        result.IsValid.ShouldBeFalse();
        var fields = result.Errors.Select(error => error.PropertyName).ToArray();
        fields.ShouldContain(nameof(SetPropertyStatusCommand.Reason));
        fields.ShouldContain(nameof(SetPropertyStatusCommand.Version));
    }

    [Test]
    public async Task ListValidatorShouldEnforceStatusAndPagingBounds()
    {
        var validator = new GetPropertiesQueryValidator();
        var result = await validator.ValidateAsync(
            new GetPropertiesQuery(Search: new string('S', 101), Status: "deleted")
            {
                Page = 0,
                PageSize = 101,
            }
        );

        result.IsValid.ShouldBeFalse();
        var fields = result.Errors.Select(error => error.PropertyName).ToArray();
        fields.ShouldContain(nameof(GetPropertiesQuery.Search));
        fields.ShouldContain(nameof(GetPropertiesQuery.Status));
        fields.ShouldContain(nameof(GetPropertiesQuery.Page));
        fields.ShouldContain(nameof(GetPropertiesQuery.PageSize));
    }
}
