namespace BHMS_Backend.Infrastructure.Data;

/// <summary>
/// Last number handed out for one resource inside a Property. It only ever increases, so a
/// number is never reused. The row is changed by one atomic upsert, not by EF.
/// </summary>
internal sealed class PropertySequenceCounter
{
    public const int ResourceMaxLength = 64;

    public Guid PropertyId { get; set; }
    public string Resource { get; set; } = string.Empty;
    public int LastSequence { get; set; }
}
