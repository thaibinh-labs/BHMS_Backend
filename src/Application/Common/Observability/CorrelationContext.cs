using System.Diagnostics;

namespace BHMS_Backend.Application.Common.Observability;

public static class CorrelationContext
{
    public static string TraceId => Activity.Current?.TraceId.ToString() ?? string.Empty;
}
