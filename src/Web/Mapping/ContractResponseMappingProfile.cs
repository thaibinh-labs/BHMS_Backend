using AutoMapper;
using BHMS_Backend.Application.Billing.Readings;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Contracts;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class ContractResponseMappingProfile : Profile
{
    public ContractResponseMappingProfile()
    {
        CreateMap<ContractCreatedDto, ContractCreatedResponse>();
        CreateMap<ContractUpdatedDto, ContractUpdatedResponse>();
        CreateMap<ContractSummaryDto, ContractSummaryResponse>();
        CreateMap<PagedResult<ContractSummaryDto>, PageResponse<ContractSummaryResponse>>();
        CreateMap<ContractTermsDto, ContractTermsResponse>();
        CreateMap<ContractMemberDto, ContractMemberResponse>();
        CreateMap<ContractAttachmentDto, ContractAttachmentResponse>();
        CreateMap<DepositRecordedDto, DepositRecordedResponse>();
        CreateMap<ContractDepositDto, ContractDepositResponse>();
        CreateMap<DepositSummaryDto, DepositSummaryResponse>();
        CreateMap<PagedResult<DepositSummaryDto>, PageResponse<DepositSummaryResponse>>();
        CreateMap<ContractOccupantDto, ContractOccupantResponse>();
        CreateMap<HandoverMeterDto, HandoverMeterResponse>();
        CreateMap<ContractDto, ContractResponse>();
    }
}
