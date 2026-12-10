using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record SearchRequest(
    [property: JsonRequired] string Term,
    IReadOnlyList<string>? Kinds = null,
    int? PageSize = null,
    string? DebtState = null
);

public sealed record SearchItemResponse(
    string Kind,
    Guid Id,
    Guid PropertyId,
    string PropertyCode,
    string Code,
    string Title,
    string? RoomCode,
    string? State,
    string MatchedOn,
    bool IsExactMatch,
    string? Phone,
    bool? IsOverdue,
    long? Outstanding,
    DateOnly? DueDate
);

public sealed record SearchGroupResponse(
    string Kind,
    int TotalCount,
    IReadOnlyList<SearchItemResponse> Items
);

public sealed record SearchResponse(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<SearchGroupResponse> Groups,
    IReadOnlyList<string> DeniedKinds,
    bool CanSearchDocumentNumber
);
