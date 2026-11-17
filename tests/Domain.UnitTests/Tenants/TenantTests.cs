using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Tenants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Tenants;

public sealed class TenantTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 16, 3, 0, 0, TimeSpan.Zero);

    [TestCase("Nguyễn Văn An", "NGUYEN VAN AN")]
    [TestCase("  đặng   THỊ\tđào  ", "DANG THI DAO")]
    [TestCase("Đỗ Đức", "DO DUC")]
    [TestCase("Phạm Ngọc Ánh", "PHAM NGOC ANH")]
    [TestCase("an", "AN")]
    public void NameNormalizationShouldStripAccentsCaseAndRepeatedWhitespace(
        string value,
        string expected
    ) => TenantText.NormalizeName(value).ShouldBe(expected);

    [TestCase(" 079099000123 ", "079099000123")]
    [TestCase("b-123.45/x", "B-123.45/X")]
    [TestCase("00ab", "00AB")]
    public void DocumentNumberShouldKeepLeadingZerosAndPunctuation(string value, string expected) =>
        TenantText.NormalizeDocumentNumber(value).ShouldBe(expected);

    [TestCase("0901 234 567", "0901234567")]
    [TestCase("+84 (90) 123-45.67", "+84901234567")]
    public void PhoneNormalizationShouldKeepOnlyLeadingPlusAndDigits(
        string value,
        string expected
    ) => TenantText.NormalizePhone(value).ShouldBe(expected);

    [TestCase("0901 234 567", true)]
    [TestCase("+84 (90) 123-45.67", true)]
    [TestCase("123", true)]
    [TestCase("12", false)]
    [TestCase("84+901", false)]
    [TestCase("0901/234", false)]
    [TestCase("０９０１２３", false)]
    public void PhoneRulesShouldAllowOnlyTheContractCharacters(string value, bool valid) =>
        TenantText.IsValidPhone(value, Tenant.PhoneMaxLength).ShouldBe(valid);

    [TestCase("a@b", true)]
    [TestCase("an.nguyen@example.vn", true)]
    [TestCase("@b", false)]
    [TestCase("a@", false)]
    [TestCase("a@b@c", false)]
    [TestCase("a b@c", false)]
    public void EmailRulesShouldBeBasicSyntaxOnly(string value, bool valid) =>
        TenantText.IsValidEmail(value, Tenant.EmailMaxLength).ShouldBe(valid);

    [Test]
    public void LengthsShouldCountCodePointsAfterTrimming()
    {
        var astral = string.Concat(Enumerable.Repeat("😀", 200));
        astral.Length.ShouldBe(400);
        TenantText.IsRequired($"  {astral}  ", Tenant.FullNameMaxLength).ShouldBeTrue();
        TenantText.IsRequired(astral + "a", Tenant.FullNameMaxLength).ShouldBeFalse();
    }

    [TestCase("line\nbreak", true, true)]
    [TestCase("line\r\nbreak", true, true)]
    [TestCase("line\rbreak", true, false)]
    [TestCase("line\nbreak", false, false)]
    [TestCase("tab\tinside", true, false)]
    [TestCase("   ", false, true)]
    public void ControlCharactersShouldBeRejectedExceptApprovedNewlines(
        string value,
        bool allowNewlines,
        bool valid
    ) => TenantText.IsOptional(value, 100, allowNewlines).ShouldBe(valid);

    [Test]
    public void MinimalCreateShouldBeActiveWithOnePreparationLinkAndNoInventedValues()
    {
        var propertyId = Guid.CreateVersion7();
        var tenant = Tenant.Create(
            propertyId,
            new TenantProfile("  Nguyễn Văn An  ", Phone: "   ", Note: ""),
            null,
            null,
            s_now
        );

        tenant.FullName.ShouldBe("Nguyễn Văn An");
        tenant.NormalizedFullName.ShouldBe("NGUYEN VAN AN");
        tenant.Status.ShouldBe(TenantStatus.Active);
        tenant.Phone.ShouldBeNull();
        tenant.NormalizedPhone.ShouldBeNull();
        tenant.Note.ShouldBeNull();
        tenant.Gender.ShouldBeNull();
        tenant.EmergencyContact.ShouldBeNull();
        tenant.IdentityDocument.ShouldBeNull();
        var link = tenant.PropertyLinks.ShouldHaveSingleItem();
        link.TenantId.ShouldBe(tenant.Id);
        link.PropertyId.ShouldBe(propertyId);
        link.StartedAt.ShouldBe(s_now);
        link.IsActive.ShouldBeTrue();
    }

    [Test]
    public void FreeTextShouldKeepInnerNewlinesAndAccentsAsEntered()
    {
        var tenant = Tenant.Create(
            Guid.CreateVersion7(),
            new TenantProfile("Lê", PermanentAddress: " Số 1\r\nPhường Bến Nghé ", Phone: "+84 90"),
            EmergencyContact.Create(" Mẹ ", "  ", null, " me@example.vn "),
            IdentityDocument.Create(IdentityDocumentType.Cccd, " 0790ab ", null, null),
            s_now
        );

        tenant.PermanentAddress.ShouldBe("Số 1\r\nPhường Bến Nghé");
        tenant.NormalizedPhone.ShouldBe("+8490");
        tenant.EmergencyContact!.Name.ShouldBe("Mẹ");
        tenant.EmergencyContact.Relationship.ShouldBeNull();
        tenant.EmergencyContact.Email.ShouldBe("me@example.vn");
        tenant.IdentityDocument!.Number.ShouldBe("0790ab");
        tenant.IdentityDocument.NormalizedNumber.ShouldBe("0790AB");
    }

    [Test]
    public void InvariantsShouldRejectMissingNameUnknownValuesAndIncompleteComponents()
    {
        Should.Throw<ArgumentException>(() => Create(new TenantProfile("   ")));
        Should.Throw<ArgumentException>(() => Create(new TenantProfile("A", Gender: "Male")));
        Should.Throw<ArgumentException>(() => Create(new TenantProfile("A", Note: "a\u0007")));
        Should.Throw<ArgumentException>(() => EmergencyContact.Create("Mẹ", null, " ", null));
        Should.Throw<ArgumentException>(() => EmergencyContact.Create(" ", null, "0901", null));
        Should.Throw<ArgumentException>(() => IdentityDocument.Create("cccd", "1", null, null));
        Should.Throw<ArgumentException>(() =>
            IdentityDocument.Create(IdentityDocumentType.Passport, " ", null, null)
        );
    }

    [Test]
    public void IssueDateShouldNotPrecedeDateOfBirth()
    {
        var birth = new DateOnly(2000, 1, 2);
        Should.Throw<ArgumentException>(() =>
            Create(
                new TenantProfile("A", DateOfBirth: birth),
                IdentityDocument.Create(IdentityDocumentType.Other, "X", birth.AddDays(-1), null)
            )
        );
        Create(
            new TenantProfile("A", DateOfBirth: birth),
            IdentityDocument.Create(IdentityDocumentType.Other, "X", birth, null)
        )
            .IdentityDocument!.IssueDate.ShouldBe(birth);
    }

    // 2026-11-16T17:00Z is 2026-11-17 00:00 in Asia/Ho_Chi_Minh (UTC+7).
    [TestCase("2026-11-16T16:59:59Z", "2026-11-16")]
    [TestCase("2026-11-16T17:00:00Z", "2026-11-17")]
    public void TodayShouldFollowTheBusinessCalendarAroundUtcMidnight(string instant, string today)
    {
        var now = DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture);
        var businessToday = DateOnly.Parse(
            today,
            System.Globalization.CultureInfo.InvariantCulture
        );
        BusinessCalendar.Today(now).ShouldBe(businessToday);

        Tenant
            .Create(
                Guid.CreateVersion7(),
                new TenantProfile("A", DateOfBirth: businessToday),
                null,
                IdentityDocument.Create(IdentityDocumentType.Cccd, "1", businessToday, null),
                now
            )
            .DateOfBirth.ShouldBe(businessToday);
        Should.Throw<ArgumentException>(() =>
            Tenant.Create(
                Guid.CreateVersion7(),
                new TenantProfile("A", DateOfBirth: businessToday.AddDays(1)),
                null,
                null,
                now
            )
        );
        Should.Throw<ArgumentException>(() =>
            Tenant.Create(
                Guid.CreateVersion7(),
                new TenantProfile("A"),
                null,
                IdentityDocument.Create(
                    IdentityDocumentType.Cccd,
                    "1",
                    businessToday.AddDays(1),
                    null
                ),
                now
            )
        );
    }

    [Test]
    public void EndedLinkShouldStayEnded()
    {
        var link = Create(new TenantProfile("A")).PropertyLinks.Single();
        Should.Throw<ArgumentException>(() => link.End(s_now.AddTicks(-1)));
        link.End(s_now);
        link.IsActive.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => link.End(s_now));
    }

    [Test]
    public void StatusShouldUseCanonicalValues()
    {
        TenantStatus.Active.ToCanonicalValue().ShouldBe("active");
        TenantStatus.Inactive.ToCanonicalValue().ShouldBe("inactive");
        TenantStatusExtensions.FromCanonicalValue("inactive").ShouldBe(TenantStatus.Inactive);
        Should.Throw<ArgumentException>(() => TenantStatusExtensions.FromCanonicalValue("Active"));
    }

    private static Tenant Create(TenantProfile profile, IdentityDocument? document = null) =>
        Tenant.Create(Guid.CreateVersion7(), profile, null, document, s_now);
}
