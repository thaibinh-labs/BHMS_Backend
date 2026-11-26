using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Endpoints;

namespace BHMS_Backend.Web.FunctionalTests.Modules;

/// <summary>Each request member reaches its own command member: the strings share one type.</summary>
public sealed class TenantInputMappingTests
{
    [Test]
    public void EmergencyContactShouldKeepEveryMemberInPlace()
    {
        var input = Tenants.ToInput(
            new EmergencyContactRequest("Name", "Relation", "Phone", "Mail")
        );

        input.ShouldNotBeNull();
        (input.Name, input.Relationship, input.Phone, input.Email).ShouldBe(
            ("Name", "Relation", "Phone", "Mail")
        );
    }

    [Test]
    public void IdentityDocumentShouldKeepEveryMemberInPlace()
    {
        var issued = new DateOnly(2020, 1, 2);

        var input = Tenants.ToInput(new IdentityDocumentRequest("Type", "Number", issued, "Place"));

        input.ShouldNotBeNull();
        (input.Type, input.Number, input.IssueDate, input.IssuePlace).ShouldBe(
            ("Type", "Number", issued, "Place")
        );
    }

    [Test]
    public void AMissingNestedObjectShouldStayNull()
    {
        Tenants.ToInput((EmergencyContactRequest?)null).ShouldBeNull();
        Tenants.ToInput((IdentityDocumentRequest?)null).ShouldBeNull();
    }
}
