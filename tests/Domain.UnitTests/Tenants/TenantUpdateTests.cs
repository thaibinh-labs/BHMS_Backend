using BHMS_Backend.Domain.Tenants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Tenants;

public sealed class TenantUpdateTests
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
    public void UpdateShouldReportOnlyTheFieldsThatChanged()
    {
        var tenant = NewTenant();

        var changed = tenant.UpdateProfile(
            new TenantProfile("Nguyễn Văn Bình", Phone: "0901 234 567", Note: "mới"),
            EmergencyContact.Create("Mẹ", null, "0902 000 111", null),
            IdentityDocument.Create(IdentityDocumentType.Cccd, "079099000123", null, null),
            s_now
        );

        changed.ShouldBe([TenantFields.FullName, TenantFields.Note]);
        tenant.FullName.ShouldBe("Nguyễn Văn Bình");
        tenant.NormalizedFullName.ShouldBe("NGUYEN VAN BINH");
        tenant.Note.ShouldBe("mới");
    }

    [Test]
    public void UpdateWithTheSameValuesShouldReportNoChange()
    {
        var tenant = NewTenant();

        var changed = tenant.UpdateProfile(
            new TenantProfile("  Nguyễn Văn An ", Phone: "0901 234 567", Note: "ghi chú"),
            EmergencyContact.Create("Mẹ", null, "0902 000 111", null),
            IdentityDocument.Create(IdentityDocumentType.Cccd, " 079099000123 ", null, null),
            s_now
        );

        changed.ShouldBeEmpty();
    }

    [Test]
    public void ClearingOptionalValuesShouldRemoveThemAndReportThem()
    {
        var tenant = NewTenant();

        var changed = tenant.UpdateProfile(new TenantProfile("Nguyễn Văn An"), null, null, s_now);

        changed.ShouldBe([
            TenantFields.Phone,
            TenantFields.Note,
            TenantFields.EmergencyContact,
            TenantFields.IdentityDocument,
        ]);
        tenant.Phone.ShouldBeNull();
        tenant.NormalizedPhone.ShouldBeNull();
        tenant.EmergencyContact.ShouldBeNull();
        tenant.IdentityDocument.ShouldBeNull();
    }

    [Test]
    public void ReplacingTheDocumentNumberShouldUpdateTheNormalizedKey()
    {
        var tenant = NewTenant();

        var changed = tenant.UpdateProfile(
            new TenantProfile("Nguyễn Văn An", Phone: "0901 234 567", Note: "ghi chú"),
            tenant.EmergencyContact,
            IdentityDocument.Create(IdentityDocumentType.Passport, "b123", null, null),
            s_now
        );

        changed.ShouldBe([TenantFields.IdentityDocument]);
        tenant.IdentityDocument!.NormalizedNumber.ShouldBe("B123");
    }

    [Test]
    public void InvalidUpdateShouldLeaveTheTenantUnchanged()
    {
        var tenant = NewTenant();

        Should.Throw<ArgumentException>(() =>
            tenant.UpdateProfile(new TenantProfile("   "), null, null, s_now)
        );
        Should.Throw<ArgumentException>(() =>
            tenant.UpdateProfile(
                new TenantProfile("A", DateOfBirth: new DateOnly(2026, 11, 22)),
                null,
                null,
                s_now
            )
        );

        tenant.FullName.ShouldBe("Nguyễn Văn An");
        tenant.IdentityDocument.ShouldNotBeNull();
    }
}
