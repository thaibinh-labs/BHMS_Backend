using AutoMapper;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Web.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests.Modules;

public sealed class UserAccountContractTests
{
    [Test]
    public async Task RequestMappingShouldPreserveMissingObjectsForApplicationValidation()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        var command = mapper.Map<CreateUserAccountCommand>(
            new CreateUserAccountRequest(null!, null!, null!, "")
        );
        var errors = new CreateUserAccountCommandValidator().Validate(command).Errors;
        errors
            .Select(error => error.PropertyName)
            .ShouldBe(["profile", "credentials", "access", "reason"]);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task RequestMappingShouldPreserveMalformedAssignmentCollections(
        bool missingCollection
    )
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        var command = mapper.Map<CreateUserAccountCommand>(
            new CreateUserAccountRequest(
                new("person@example.com", "Person"),
                new(" Password1! "),
                new(false, missingCollection ? null! : [null!]),
                "Onboarding"
            )
        );
        new CreateUserAccountCommandValidator()
            .Validate(command)
            .Errors.Select(error => error.PropertyName)
            .ShouldBe(["access.assignments"]);
        command.Credentials.InitialPassword.ShouldBe(" Password1! ");
    }

    [Test]
    public async Task ResponseMappingShouldPreserveMetadataAndSeparateAssignmentsFromApplicationTypes()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        var id = Guid.NewGuid();
        var propertyId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var version = Guid.NewGuid();
        var response = mapper.Map<UserAccountResponse>(
            new UserAccountDto(
                id,
                "person@example.com",
                "Person",
                false,
                false,
                version,
                [new(propertyId, roleId, ["property.read"])],
                null,
                null,
                null,
                null
            )
        );
        response.Id.ShouldBe(id);
        response.AccessVersion.ShouldBe(version);
        response.CreatedAtUtc.ShouldBeNull();
        response.CreatedByUserId.ShouldBeNull();
        response.LastModifiedAtUtc.ShouldBeNull();
        response.LastModifiedByUserId.ShouldBeNull();
        response.Assignments.Single().PropertyId.ShouldBe(propertyId);
        response.Assignments.Single().RoleId.ShouldBe(roleId);
        response.Assignments.Single().ExtraCapabilities.ShouldBe(["property.read"]);
    }
}
