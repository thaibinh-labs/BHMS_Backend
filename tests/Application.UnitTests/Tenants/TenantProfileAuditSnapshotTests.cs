using BHMS_Backend.Application.Tenants.Auditing;
using BHMS_Backend.Domain.Tenants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Tenants;

public sealed class TenantProfileAuditSnapshotTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 20, 3, 0, 0, TimeSpan.Zero);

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
        var tenant = NewTenant();
        var before = TenantProfileAuditSnapshot.Capture(tenant);

        tenant.UpdateProfile(
            new TenantProfile("Nguyễn Văn Bình", Phone: "0901 234 567", Note: "mới"),
            EmergencyContact.Create("Mẹ", null, "0902 000 111", null),
            IdentityDocument.Create(IdentityDocumentType.Cccd, "079099000123", null, null),
            s_now
        );

        before
            .ChangedFieldsTo(TenantProfileAuditSnapshot.Capture(tenant))
            .ShouldBe(["FullName", "Note"]);
    }

    [Test]
    public void TheSameValuesShouldReportNoChange()
    {
        var tenant = NewTenant();
        var before = TenantProfileAuditSnapshot.Capture(tenant);

        tenant.UpdateProfile(
            new TenantProfile("  Nguyễn Văn An ", Phone: "0901 234 567", Note: "ghi chú"),
            EmergencyContact.Create("Mẹ", null, "0902 000 111", null),
            IdentityDocument.Create(IdentityDocumentType.Cccd, " 079099000123 ", null, null),
            s_now
        );

        before.ChangedFieldsTo(TenantProfileAuditSnapshot.Capture(tenant)).ShouldBeEmpty();
    }

    [Test]
    public void ClearingNestedValuesShouldReportThem()
    {
        var tenant = NewTenant();
        var before = TenantProfileAuditSnapshot.Capture(tenant);

        tenant.UpdateProfile(new TenantProfile("Nguyễn Văn An"), null, null, s_now);

        before
            .ChangedFieldsTo(TenantProfileAuditSnapshot.Capture(tenant))
            .ShouldBe(["Phone", "Note", "EmergencyContact", "IdentityDocument"]);
    }
}
