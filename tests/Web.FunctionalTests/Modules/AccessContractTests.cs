using AutoMapper;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Web.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests.Modules;

public sealed class AccessContractTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task AssignmentMappingShouldPreserveMalformedNestedInput(bool missingAssignment)
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        var assignments = mapper.Map<PropertyAccessAssignment[]>(
            new PropertyAccessAssignmentContract[]
            {
                missingAssignment ? null! : new(Guid.NewGuid(), Guid.NewGuid(), null!),
            }
        );

        AccessInputRules
            .Assignments(assignments)
            .Error.FieldErrors.Keys.ShouldBe([
                missingAssignment ? "assignments" : "extraCapabilities",
            ]);
    }

    [Test]
    public async Task AccessResponsesShouldPreserveRevisionScopeAndPagingMetadata()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        var userId = Guid.NewGuid();
        var propertyId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var version = Guid.NewGuid();
        var document = mapper.Map<UserAccessResponse>(
            new UserAccessDto(userId, version, false, [new(propertyId, roleId, ["property.read"])])
        );
        document.UserId.ShouldBe(userId);
        document.AccessVersion.ShouldBe(version);
        document
            .Assignments.Single()
            .ShouldBe(
                new PropertyAccessAssignmentContract(
                    propertyId,
                    roleId,
                    document.Assignments.Single().ExtraCapabilities
                )
            );
        document.Assignments.Single().ExtraCapabilities.ShouldBe(["property.read"]);

        var role = mapper.Map<RoleAccessResponse>(
            new RoleAccessDto(roleId, "Role", propertyId, true, false, version, ["property.read"])
        );
        role.Version.ShouldBe(version);
        role.PropertyId.ShouldBe(propertyId);
        role.Capabilities.ShouldBe(["property.read"]);
        var state = mapper.Map<PropertyAccessResponse>(
            new PropertyAccess(
                propertyId,
                roleId,
                "Role",
                ["property.read"],
                [],
                ["property.read"],
                version,
                false
            )
        );
        state.AccessVersion.ShouldBe(version);
        state.EffectiveCapabilities.ShouldBe(["property.read"]);

        var page = mapper.Map<PageResponse<AccessUserSummaryResponse>>(
            new PagedResult<AccessUserSummaryDto>([new(userId, "Person", true, false)], 7, 3, 2)
        );
        page.TotalCount.ShouldBe(7);
        page.Page.ShouldBe(3);
        page.PageSize.ShouldBe(2);
        page.Items.Single().Id.ShouldBe(userId);
    }
}
