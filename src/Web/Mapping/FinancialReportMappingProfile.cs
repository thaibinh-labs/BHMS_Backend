using AutoMapper;
using BHMS_Backend.Application.Reports.Financial;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class FinancialReportMappingProfile : Profile
{
    public FinancialReportMappingProfile()
    {
        CreateMap<RevenueFiguresDto, RevenueFiguresResponse>();
        CreateMap<PeriodChangeDto, PeriodChangeResponse>();
        CreateMap<RevenueComparisonDto, RevenueComparisonResponse>();
        CreateMap<DebtFiguresDto, DebtFiguresResponse>();
        CreateMap<DepositFiguresDto, DepositFiguresResponse>();
        CreateMap<UnallocatedFiguresDto, UnallocatedFiguresResponse>();
        CreateMap<FinancialFiguresDto, FinancialFiguresResponse>();
        CreateMap<FinancialPropertyDto, FinancialPropertyResponse>();
        CreateMap<RevenueMethodDto, RevenueMethodResponse>();
        CreateMap<DateRangeDto, DateRangeResponse>();
        CreateMap<FinancialSummaryDto, FinancialSummaryResponse>();
        CreateMap<RevenueMonthDto, RevenueMonthResponse>();
        CreateMap<RevenueSeriesDto, RevenueSeriesResponse>();
        CreateMap<DebtBucketsDto, DebtBucketsResponse>();
        CreateMap<DebtRoomDto, DebtRoomResponse>();
        CreateMap<DebtBreakdownDto, DebtBreakdownResponse>();
    }
}
