using AutoMapper;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Application.Reports.Operational;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Mapping;

public sealed class ReportResponseMappingProfile : Profile
{
    public ReportResponseMappingProfile()
    {
        CreateMap<OperationalFiguresDto, OperationalFiguresResponse>();
        CreateMap<OperationalPropertyDto, OperationalPropertyResponse>();
        CreateMap<OperationalSummaryDto, OperationalSummaryResponse>();
        CreateMap<OperationalRoomRowDto, OperationalRoomRowResponse>();
        CreateMap<OperationalContractRowDto, OperationalContractRowResponse>();
        CreateMap<OperationalOccupantRowDto, OperationalOccupantRowResponse>();
        CreateMap<
            ReportPage<OperationalRoomRowDto>,
            ReportPageResponse<OperationalRoomRowResponse>
        >();
        CreateMap<
            ReportPage<OperationalContractRowDto>,
            ReportPageResponse<OperationalContractRowResponse>
        >();
        CreateMap<
            ReportPage<OperationalOccupantRowDto>,
            ReportPageResponse<OperationalOccupantRowResponse>
        >();
    }
}
