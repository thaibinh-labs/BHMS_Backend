namespace BHMS_Backend.Application.Reports.Search;

/// <summary>
/// One match. <c>Id</c> and <c>PropertyId</c> are the link target of the detail; a Debt row targets
/// its Invoice. Fields that do not apply to the kind are null.
/// </summary>
public sealed record SearchItemDto(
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
    string? Phone = null,
    bool? IsOverdue = null,
    long? Outstanding = null,
    DateOnly? DueDate = null
);

public sealed record SearchGroupDto(
    string Kind,
    int TotalCount,
    IReadOnlyList<SearchItemDto> Items
);

/// <summary>
/// DeniedKinds lists requested kinds the caller holds no capability for at any Property.
/// CanSearchDocumentNumber says whether the caller may match Tenants by document number.
/// </summary>
public sealed record SearchResultDto(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<SearchGroupDto> Groups,
    IReadOnlyList<string> DeniedKinds,
    bool CanSearchDocumentNumber
);
