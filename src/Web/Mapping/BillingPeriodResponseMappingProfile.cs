using AutoMapper;
using BHMS_Backend.Application.Billing.Charges;
using BHMS_Backend.Application.Billing.Charges.Queries.ListFinalizedCharges;
using BHMS_Backend.Application.Billing.Periods;
using BHMS_Backend.Application.Billing.Periods.Queries.GetReadingSheet;
using BHMS_Backend.Application.Billing.Readings;
using BHMS_Backend.Application.Billing.Readings.Commands.RecordPeriodicReadings;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class BillingPeriodResponseMappingProfile : Profile
{
    public BillingPeriodResponseMappingProfile()
    {
        CreateMap<BillingPeriodDto, BillingPeriodResponse>();
        CreateMap<PagedResult<BillingPeriodDto>, PageResponse<BillingPeriodResponse>>();
        CreateMap<ReadingSheetRowDto, ReadingSheetRowResponse>();
        CreateMap<ReadingSheetDto, ReadingSheetResponse>();
        CreateMap<RecordedReadingDto, RecordedReadingResponse>();
        CreateMap<RejectedReadingDto, RejectedReadingResponse>();
        CreateMap<PeriodicReadingsResultDto, PeriodicReadingsResultResponse>();
        CreateMap<MeterReadingRowDto, MeterReadingRowResponse>();
        CreateMap<ServiceUsageDto, ServiceUsageResponse>();
        CreateMap<ChargeSegmentDto, ChargeSegmentResponse>();
        CreateMap<ChargeLineDto, ChargeLineResponse>();
        CreateMap<ChargeBlockerDto, ChargeBlockerResponse>();
        CreateMap<ContractUsageDto, ContractUsageResponse>();
        CreateMap<ContractChargesDto, ContractChargesResponse>();
        CreateMap<PeriodChargesDto, PeriodChargesResponse>();
        CreateMap<FinalizedChargeDto, FinalizedChargeResponse>();
        CreateMap<PagedResult<MeterReadingRowDto>, PageResponse<MeterReadingRowResponse>>();
    }
}
