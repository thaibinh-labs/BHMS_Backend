using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Reports.Common;

internal static class ReportVisibility
{
    /// <summary>Whether the reader holds the capability at a Property of the report.</summary>
    internal static Func<Guid, bool> Holds(PropertyScope access, string capability) =>
        access.HasGlobalAccess
            ? _ => true
            : propertyId => access.CapabilitiesAt(propertyId).Contains(capability);
}
