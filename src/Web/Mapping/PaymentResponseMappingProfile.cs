using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Payments;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class PaymentResponseMappingProfile : Profile
{
    public PaymentResponseMappingProfile()
    {
        CreateMap<PaymentAllocationDto, PaymentAllocationResponse>();
        CreateMap<PaymentRefundDto, PaymentRefundResponse>();
        CreateMap<PaymentDto, PaymentResponse>();
        CreateMap<PaymentSummaryRowDto, PaymentSummaryResponse>();
        CreateMap<PagedResult<PaymentSummaryRowDto>, PageResponse<PaymentSummaryResponse>>();
        CreateMap<PaymentChangedDto, PaymentChangedResponse>();
        CreateMap<PaymentTotalsDto, PaymentTotalsResponse>();
        CreateMap<DebtRowDto, DebtRowResponse>();
        CreateMap<PagedResult<DebtRowDto>, PageResponse<DebtRowResponse>>();
        CreateMap<DebtTotalsDto, DebtTotalsResponse>();
    }
}
