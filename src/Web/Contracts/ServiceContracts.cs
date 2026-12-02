using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record CreateServiceRequest(
    [property: JsonRequired] string Code,
    [property: JsonRequired] string Name,
    [property: JsonRequired] string Category,
    [property: JsonRequired] string SeriesName,
    [property: JsonRequired] string Timing,
    InitialPriceRequest? InitialPrice = null
);

public sealed record InitialPriceRequest(
    [property: JsonRequired] string StartMonth,
    [property: JsonRequired] string Method,
    long? UnitPrice = null,
    long? FixedAmount = null
);

public sealed record UpdateServiceRequest(
    [property: JsonRequired] string Name,
    [property: JsonRequired] uint Version
);

public sealed record CreatePolicySeriesRequest(
    [property: JsonRequired] string Name,
    [property: JsonRequired] string Timing
);

public sealed record UpdatePolicySeriesRequest(
    [property: JsonRequired] string Name,
    [property: JsonRequired] uint Version
);

public sealed record PolicyVersionRequest(
    [property: JsonRequired] string StartMonth,
    [property: JsonRequired] string Method,
    long? UnitPrice = null,
    long? FixedAmount = null,
    string? Note = null
);

public sealed record UpdatePolicyVersionRequest(
    [property: JsonRequired] string StartMonth,
    [property: JsonRequired] string Method,
    [property: JsonRequired] uint Version,
    long? UnitPrice = null,
    long? FixedAmount = null,
    string? Note = null,
    string? Reason = null
);

public sealed record CancelPolicyVersionRequest(
    [property: JsonRequired] string Reason,
    [property: JsonRequired] uint Version
);

public sealed record ServiceChangedResponse(Guid Id, Guid ServiceId, uint Version);

public sealed record PolicyVersionResponse(
    Guid Id,
    string StartMonth,
    string Method,
    long? UnitPrice,
    long? FixedAmount,
    string? Note,
    string Status,
    uint Version
);

public sealed record PolicySeriesResponse(
    Guid Id,
    string Name,
    string Timing,
    bool IsDefault,
    uint Version,
    IReadOnlyList<PolicyVersionResponse> Versions
);

public sealed record ServiceResponse(
    Guid Id,
    string Code,
    string Name,
    string Category,
    uint Version,
    IReadOnlyList<PolicySeriesResponse> Series
);
