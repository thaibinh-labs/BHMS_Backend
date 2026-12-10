using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Invoices;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class InvoiceResponseMappingProfile : Profile
{
    public InvoiceResponseMappingProfile()
    {
        CreateMap<InvoiceRecipientDto, InvoiceRecipientResponse>();
        CreateMap<InvoiceLineDto, InvoiceLineResponse>();
        CreateMap<InvoiceAdjustmentDto, InvoiceAdjustmentResponse>();
        CreateMap<InvoiceAllocationDto, InvoiceAllocationResponse>();
        CreateMap<InvoiceWarningDto, InvoiceWarningResponse>();
        CreateMap<InvoiceDto, InvoiceResponse>();
        CreateMap<InvoiceSummaryDto, InvoiceSummaryResponse>();
        CreateMap<PagedResult<InvoiceSummaryDto>, PageResponse<InvoiceSummaryResponse>>();
        CreateMap<InvoiceChangedDto, InvoiceChangedResponse>();
        CreateMap<InvoiceSettlementDto, InvoiceSettlementResponse>();
        CreateMap<InvoiceDraftFailureDto, InvoiceDraftFailureResponse>();
        CreateMap<InvoiceDraftResultDto, InvoiceDraftResultResponse>();
        CreateMap<InvoiceDraftsDto, InvoiceDraftsResponse>();
    }
}
