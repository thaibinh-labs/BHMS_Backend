using BHMS_Backend.Domain.Tenants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Tenants;

public sealed class TenantAttachmentTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 21, 3, 0, 0, TimeSpan.Zero);

    private static Tenant TenantWithDocument() =>
        Tenant.Create(
            Guid.CreateVersion7(),
            new TenantProfile("Nguyễn Văn An"),
            null,
            IdentityDocument.Create(IdentityDocumentType.Cccd, "079099000123", null, null),
            s_now
        );

    [Test]
    public void ASideShouldHoldOneFileAndReplacingItShouldReturnTheOldKey()
    {
        var tenant = TenantWithDocument();
        var later = s_now.AddHours(1);

        var first = tenant.SetAttachment(
            AttachmentSide.Front,
            "image/jpeg",
            100,
            "k1",
            s_now,
            out var none
        );
        var again = tenant.SetAttachment(
            AttachmentSide.Front,
            "image/png",
            200,
            "k2",
            later,
            out var replaced
        );

        none.ShouldBeNull();
        replaced.ShouldBe("k1");
        again.ShouldBeSameAs(first);
        again.BlobKey.ShouldBe("k2");
        again.ContentType.ShouldBe("image/png");
        again.UploadedAt.ShouldBe(later);
        tenant.Attachments.Count.ShouldBe(1);
        tenant.LastModified.ShouldBe(later);
    }

    [Test]
    public void ATenantShouldHoldAtMostTheFrontAndTheBack()
    {
        var tenant = TenantWithDocument();

        tenant.SetAttachment(AttachmentSide.Front, "image/jpeg", 100, "k1", s_now, out _);
        tenant.SetAttachment(AttachmentSide.Back, "application/pdf", 100, "k2", s_now, out _);

        tenant
            .Attachments.Select(file => file.Side)
            .ShouldBe([AttachmentSide.Front, AttachmentSide.Back]);
        Should.Throw<ArgumentException>(() =>
            tenant.SetAttachment("side", "image/jpeg", 100, "k3", s_now, out _)
        );
    }

    [Test]
    public void AFileNeedsAnIdentityDocumentAndAValidSize()
    {
        var withoutDocument = Tenant.Create(
            Guid.CreateVersion7(),
            new TenantProfile("A"),
            null,
            null,
            s_now
        );
        var tenant = TenantWithDocument();

        Should.Throw<InvalidOperationException>(() =>
            withoutDocument.SetAttachment(
                AttachmentSide.Front,
                "image/jpeg",
                100,
                "k",
                s_now,
                out _
            )
        );
        Should.Throw<ArgumentException>(() =>
            tenant.SetAttachment(AttachmentSide.Front, "image/jpeg", 0, "k", s_now, out _)
        );
        Should.Throw<ArgumentException>(() =>
            tenant.SetAttachment(
                AttachmentSide.Front,
                "image/jpeg",
                TenantAttachment.MaxSize + 1,
                "k",
                s_now,
                out _
            )
        );
        tenant
            .SetAttachment(
                AttachmentSide.Front,
                "image/jpeg",
                TenantAttachment.MaxSize,
                "k",
                s_now,
                out _
            )
            .Size.ShouldBe(TenantAttachment.MaxSize);
    }

    [Test]
    public void RemovingShouldDropTheSideAndRejectAMissingOne()
    {
        var tenant = TenantWithDocument();
        tenant.SetAttachment(AttachmentSide.Front, "image/jpeg", 100, "k1", s_now, out _);
        tenant.SetAttachment(AttachmentSide.Back, "image/jpeg", 100, "k2", s_now, out _);

        var removed = tenant.RemoveAttachment(AttachmentSide.Front, s_now.AddHours(1));

        removed.BlobKey.ShouldBe("k1");
        tenant.Attachments.Count.ShouldBe(1);
        Should.Throw<InvalidOperationException>(() =>
            tenant.RemoveAttachment(AttachmentSide.Front, s_now)
        );
        tenant.RemoveAllAttachments().Select(file => file.BlobKey).ShouldBe(["k2"]);
        tenant.Attachments.ShouldBeEmpty();
    }
}
