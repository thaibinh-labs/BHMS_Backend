using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record SetContractServiceRequest(
    [property: JsonRequired] Guid ServiceId,
    [property: JsonRequired] string StartMonth,
    [property: JsonRequired] string Choice,
    [property: JsonRequired] string Reason,
    Guid? SeriesId = null
);

public sealed record ResolvedServiceResponse(
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string Category,
    string Source,
    bool Applies,
    Guid? SeriesId,
    string? SeriesName,
    string? Timing,
    PolicyVersionResponse? Version
);

public sealed record ServiceAssignmentResponse(
    Guid Id,
    Guid ServiceId,
    string StartMonth,
    string Choice,
    Guid? SeriesId,
    string? SeriesName,
    string Reason,
    DateTimeOffset CreatedAt
);

public sealed record ContractServicesResponse(
    string Month,
    IReadOnlyList<ResolvedServiceResponse> Services,
    IReadOnlyList<ServiceAssignmentResponse> Assignments
);
