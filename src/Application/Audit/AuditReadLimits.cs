namespace BHMS_Backend.Application.Audit;

public static class AuditReadLimits
{
    public const int CursorMaxLength = 8192;
    public const int SearchMaxLength = 100;
    public const int EventsMaxLimit = 100;
    public const int ActorsMaxLimit = 50;
    public const int EventsDefaultLimit = 50;
    public const int ActorsDefaultLimit = 20;
}
