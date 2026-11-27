using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Tenants.Auditing;
using BHMS_Backend.Domain.Tenants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Tenants;

public sealed class TenantAuditMappingTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 20, 3, 0, 0, TimeSpan.Zero);

    private static readonly AuditCatalog s_catalog = new(
        [new TenantAuditDefinitions()],
        AuditVisibilityRequirement.Owner
    );

    private AuditScope _scope = null!;

    [SetUp]
    public void SetUp() => _scope = new(s_catalog);

    private static Tenant NewTenant() =>
        Tenant.Create(
            Guid.CreateVersion7(),
            new TenantProfile("Nguyễn Văn An", Phone: "0901 234 567", Note: "ghi chú"),
            EmergencyContact.Create("Mẹ", null, "0902 000 111", null),
            IdentityDocument.Create(IdentityDocumentType.Cccd, "079099000123", null, null),
            s_now
        );

    [Test]
    public void ChangedFieldsShouldListOnlyWhatDiffers()
    {
        var tenant = Loaded(NewTenant());

        tenant.UpdateProfile(
            new TenantProfile("Nguyễn Văn Bình", Phone: "0901 234 567", Note: "mới"),
            EmergencyContact.Create("Mẹ", null, "0902 000 111", null),
            IdentityDocument.Create(IdentityDocumentType.Cccd, "079099000123", null, null),
            s_now
        );

        Update(tenant).ShouldBe([new("ChangedFields", null, "FullName,Note")]);
    }

    [Test]
    public void TheSameValuesShouldReportNoChange()
    {
        var tenant = Loaded(NewTenant());

        tenant.UpdateProfile(
            new TenantProfile("  Nguyễn Văn An ", Phone: "0901 234 567", Note: "ghi chú"),
            EmergencyContact.Create("Mẹ", null, "0902 000 111", null),
            IdentityDocument.Create(IdentityDocumentType.Cccd, " 079099000123 ", null, null),
            s_now
        );

        Update(tenant).ShouldBeEmpty();
        _scope.Changed(tenant).ShouldBeEmpty();
    }

    [Test]
    public void ClearingNestedValuesShouldReportThem()
    {
        var tenant = Loaded(NewTenant());

        tenant.UpdateProfile(new TenantProfile("Nguyễn Văn An"), null, null, s_now);

        Update(tenant)
            .ShouldBe([new("ChangedFields", null, "Phone,Note,EmergencyContact,IdentityDocument")]);
        _scope.Changed(tenant).ShouldContain(TenantAuditDefinitions.IdentityDocumentField);
    }

    [Test]
    public void CreationShouldRecordOnlyWhetherADocumentExists()
    {
        var tenant = NewTenant();
        _scope.Track(tenant, added: true);
        var create = s_catalog.Find(AuditAction.CreateTenant, AuditResourceType.Tenant)!;

        _scope.Captured(create, tenant.Id).ShouldBe([new("HasIdentityDocument", null, "true")]);
    }

    private Tenant Loaded(Tenant tenant)
    {
        _scope.Track(tenant, added: false);
        return tenant;
    }

    private AuditFieldChange[] Update(Tenant tenant) =>
        _scope
            .Captured(
                s_catalog.Find(AuditAction.UpdateTenant, AuditResourceType.Tenant)!,
                tenant.Id
            )
            .ToArray();
}
