using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.UnitTests.Audit;

internal static class AuditDefinitionExtensions
{
    public static AuditOperationDefinition Definition(
        this IAuditDefinitionProvider provider,
        string action
    ) => provider.Definitions.Single(definition => definition.Action == action);
}
