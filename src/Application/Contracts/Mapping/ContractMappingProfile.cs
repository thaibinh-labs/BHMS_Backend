using AutoMapper;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Mapping;

/// <summary>Owned values only; which fields a reader sees stays explicit in the use case.</summary>
public sealed class ContractMappingProfile : Profile
{
    private const string BillingCycle = "monthly";

    public ContractMappingProfile()
    {
        CreateMap<ContractTerms, ContractTermsDto>()
            .ForCtorParam(
                nameof(ContractTermsDto.Currency),
                option => option.MapFrom(_ => CurrencyCodes.Vnd)
            )
            .ForCtorParam(
                nameof(ContractTermsDto.BillingCycle),
                option => option.MapFrom(_ => BillingCycle)
            );
        CreateMap<ContractDeposit, ContractDepositDto>()
            .ForCtorParam(
                nameof(ContractDepositDto.Status),
                option => option.MapFrom(source => source.Status.ToCanonicalValue())
            )
            .ForCtorParam(
                nameof(ContractDepositDto.RecordedAt),
                option => option.MapFrom(source => source.Created)
            );
        CreateMap<ContractAttachment, ContractAttachmentDto>();
        CreateMap<Contract, ContractCreatedDto>();
        CreateMap<Contract, ContractUpdatedDto>()
            .ForCtorParam(
                nameof(ContractUpdatedDto.Status),
                option => option.MapFrom(source => source.Status.ToCanonicalValue())
            );
        CreateMap<ContractDeposit, DepositRecordedDto>()
            .ForCtorParam(
                nameof(DepositRecordedDto.Status),
                option => option.MapFrom(source => source.Status.ToCanonicalValue())
            );
    }
}
