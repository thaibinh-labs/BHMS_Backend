using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts;

/// <summary>Where the Room goes when a Contract is closed (WF-CONTRACT-004).</summary>
public static class ContractRoomTarget
{
    public const string Available = RoomStatusValues.Available;
    public const string Inactive = StatusValues.Inactive;

    public static IReadOnlyList<string> All { get; } = [Available, Inactive];

    public static bool IsValid(string? value) => value is Available or Inactive;
}
