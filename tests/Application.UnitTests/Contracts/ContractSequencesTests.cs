using BHMS_Backend.Application.Contracts;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Contracts;

public sealed class ContractSequencesTests
{
    [Test]
    public void TheContractCounterShouldKeepTheNameItsStoredRowsUse() =>
        // The name is the key of the stored counter, so changing it would restart every count.
        ContractSequences.Contract.Resource.ShouldBe("Contract");
}
