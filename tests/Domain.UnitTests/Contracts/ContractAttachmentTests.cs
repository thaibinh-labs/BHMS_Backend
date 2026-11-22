using BHMS_Backend.Domain.Contracts;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Contracts;

public sealed class ContractAttachmentTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 22, 3, 0, 0, TimeSpan.Zero);

    [Test]
    public void CreateShouldKeepWhereTheFileIsAndWhatItIs()
    {
        var contractId = Guid.NewGuid();

        var file = ContractAttachment.Create(
            contractId,
            "application/pdf",
            1234,
            "contracts/x/y",
            s_now
        );

        file.ContractId.ShouldBe(contractId);
        file.ContentType.ShouldBe("application/pdf");
        file.Size.ShouldBe(1234);
        file.BlobKey.ShouldBe("contracts/x/y");
        file.UploadedAt.ShouldBe(s_now);
    }

    [TestCase(0L)]
    [TestCase(-1L)]
    [TestCase(ContractAttachment.MaxSize + 1)]
    public void CreateShouldRejectASizeOutsideOneByteToTenMegabytes(long size) =>
        Should.Throw<ArgumentException>(() =>
            ContractAttachment.Create(Guid.NewGuid(), "image/png", size, "k", s_now)
        );

    [Test]
    public void CreateShouldAcceptTheLimits()
    {
        ContractAttachment.Create(Guid.NewGuid(), "image/png", 1, "k", s_now).Size.ShouldBe(1);
        ContractAttachment
            .Create(Guid.NewGuid(), "image/png", ContractAttachment.MaxSize, "k", s_now)
            .Size.ShouldBe(10 * 1024 * 1024);
    }

    [Test]
    public void CreateShouldRejectMissingParts()
    {
        Should.Throw<ArgumentException>(() =>
            ContractAttachment.Create(Guid.Empty, "image/png", 1, "k", s_now)
        );
        Should.Throw<ArgumentException>(() =>
            ContractAttachment.Create(Guid.NewGuid(), " ", 1, "k", s_now)
        );
        Should.Throw<ArgumentException>(() =>
            ContractAttachment.Create(Guid.NewGuid(), "image/png", 1, "", s_now)
        );
    }

    [TestCase(ContractStatus.Draft, true)]
    [TestCase(ContractStatus.PendingSignature, true)]
    [TestCase(ContractStatus.Active, true)]
    [TestCase(ContractStatus.Ended, false)]
    [TestCase(ContractStatus.Cancelled, false)]
    public void OnlyAnUnfinishedOrRunningContractAllowsFileChanges(
        ContractStatus status,
        bool allowed
    )
    {
        var contract = Contract.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "TRO01",
            1,
            new DateOnly(2026, 12, 1),
            null,
            ContractTerms.Create(1, null, null, null, null, null),
            Guid.NewGuid(),
            s_now
        );
        typeof(Contract).GetProperty(nameof(Contract.Status))!.SetValue(contract, status);

        contract.AllowsFileChanges.ShouldBe(allowed);
    }
}
