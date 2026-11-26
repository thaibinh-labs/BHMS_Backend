using System.Reflection;
using System.Text.Json.Serialization.Metadata;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.Infrastructure.Security;

/// <summary>Writes a <see cref="SensitiveFieldAttribute"/> member only when the holder allows it.</summary>
internal static class SensitiveFieldJsonModifier
{
    public static void Apply(JsonTypeInfo typeInfo)
    {
        if (!typeInfo.Type.IsAssignableTo(typeof(ISensitiveFieldHolder)))
        {
            return;
        }
        foreach (var property in typeInfo.Properties)
        {
            if (
                property.AttributeProvider is MemberInfo member
                && member.IsDefined(typeof(SensitiveFieldAttribute))
            )
            {
                property.ShouldSerialize = (holder, _) =>
                    ((ISensitiveFieldHolder)holder).CanReadSensitive;
            }
        }
    }
}
