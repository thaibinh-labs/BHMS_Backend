using AutoMapper;
using BHMS_Backend.Application.Contracts;
using BHMS_Backend.Application.Contracts.Mapping;
using BHMS_Backend.Domain.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Contracts;

public sealed class ContractMappingTests
{
    private static IMapper CreateMapper()
    {
        var configuration = new MapperConfiguration(
            options =>
            {
                options.ShouldUseConstructor = constructor => constructor.IsPublic;
                options.AddProfile<ContractMappingProfile>();
            },
            NullLoggerFactory.Instance
        );
        configuration.AssertConfigurationIsValid();
        return configuration.CreateMapper();
    }

    [Test]
    public void TheProfileShouldValidateOnItsOwn() => CreateMapper();

    [Test]
    public void ACommandResultShouldCarryTheContractIdentityAndStatus()
    {
        var contract = Contract.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "TRO01",
            7,
            new DateOnly(2026, 11, 1),
            null,
            ContractTerms.Create(1_000_000, null, null, null, null, null),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow
        );

        var created = CreateMapper().Map<ContractCreatedDto>(contract);
        var updated = CreateMapper().Map<ContractUpdatedDto>(contract);

        created.Code.ShouldBe("HD-TRO01-0007");
        updated.Id.ShouldBe(contract.Id);
        updated.PropertyId.ShouldBe(contract.PropertyId);
        updated.Status.ShouldBe("draft");
    }
}
