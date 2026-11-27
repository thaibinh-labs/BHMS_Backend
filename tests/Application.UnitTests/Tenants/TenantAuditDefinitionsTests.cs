using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Tenants.Auditing;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Tenants;

public sealed class TenantAuditDefinitionsTests
{
    [TestCase("FullName", true)]
    [TestCase("FullName,IdentityDocument", true)]
    [TestCase("Nguyễn Văn An", false)]
    [TestCase("FullName,Unknown", false)]
    [TestCase("", false)]
    public void ChangedFieldsShouldAcceptOnlyFieldNames(string value, bool accepted) =>
        TenantAuditDefinitions.ChangedFields.AcceptsWrite(value).ShouldBe(accepted);

    [Test]
    public void UpdateShouldRequireAReasonAndAllowOnlyNamesAndThePreviousNumber()
    {
        var update = new TenantAuditDefinitions().Definitions.Single(value =>
            value.Action == AuditAction.UpdateTenant
        );

        update.RequiresReason.ShouldBeTrue();
        update.Fields.Keys.Order().ShouldBe(["ChangedFields", "PreviousDocumentNumber"]);
    }

    [Test]
    public void ClearingTheDocumentShouldRecordThePreviousNumberWithNoAfterValue()
    {
        var change = TenantAuditDefinitions.PreviousDocumentNumber.Change("079099000123", null);

        change.Before.ShouldBe("079099000123");
        change.After.ShouldBeNull();
        TenantAuditDefinitions.PreviousDocumentNumber.AcceptsAfterWrite(null).ShouldBeTrue();
    }
}
