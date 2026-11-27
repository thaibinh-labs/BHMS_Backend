using System.Collections.Frozen;
using System.Reflection;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Auditing;

public sealed class AuditCatalog
{
    private readonly FrozenDictionary<
        (string Action, string ResourceType),
        AuditOperationDefinition
    > _definitions;
    private readonly FrozenDictionary<Type, AuditedCommand> _commands;

    public AuditVisibilityRequirement ActorAccess { get; }

    public AuditFilterOptions Options { get; }

    public AuditCatalog(
        IEnumerable<IAuditDefinitionProvider> providers,
        AuditVisibilityRequirement actorAccess,
        Assembly? commands = null
    )
    {
        Validate(actorAccess);
        ActorAccess = actorAccess;
        var definitions = new Dictionary<(string, string), AuditOperationDefinition>();

        foreach (var definition in providers.SelectMany(provider => provider.Definitions))
        {
            if (
                definition.RequiredCapability is { } capability
                && !CapabilityCatalog.IsKnown(capability)
            )
            {
                throw new ArgumentException(
                    "Audit operations must use known capabilities.",
                    nameof(providers)
                );
            }

            Validate(definition.BusinessReason);

            foreach (var field in definition.Fields.Values)
            {
                Validate(field.Visibility);
            }

            if (!definitions.TryAdd((definition.Action, definition.ResourceType), definition))
            {
                throw new ArgumentException(
                    $"Duplicate audit event definition: {definition.Action}/{definition.ResourceType}.",
                    nameof(providers)
                );
            }
        }

        _definitions = definitions.ToFrozenDictionary();
        var byAction = definitions
            .Values.GroupBy(value => value.Action, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        _commands = (commands?.GetTypes() ?? [])
            .Select(type => (Type: type, Audited: type.GetCustomAttribute<AuditedAttribute>()))
            .Where(value => value.Audited is not null)
            .ToFrozenDictionary(
                value => value.Type,
                value =>
                    AuditedCommand.Create(
                        value.Type,
                        value.Audited!,
                        action => byAction.GetValueOrDefault(action) is [var single] ? single : null
                    )
            );
        Options = new(
            Array.AsReadOnly(
                definitions
                    .Values.Select(value => value.Action)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .Select(value => new AuditOption(value, AuditDisplayLabels.Action(value)))
                    .ToArray()
            ),
            Array.AsReadOnly(
                definitions
                    .Values.Select(value => value.ResourceType)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .Select(value => new AuditOption(value, AuditDisplayLabels.ResourceType(value)))
                    .ToArray()
            ),
            Array.AsReadOnly(
                new[]
                {
                    new AuditOption(AuditOutcome.Succeeded, "Succeeded"),
                    new(AuditOutcome.Denied, "Denied"),
                }
            ),
            Array.AsReadOnly(
                new[]
                {
                    new AuditOption(AuditActorKind.User, "User"),
                    new(AuditActorKind.System, "System"),
                }
            )
        );
    }

    /// <summary>The audit declaration of a command type, or null when it is not audited.</summary>
    public AuditedCommand? Command(Type type) => _commands.GetValueOrDefault(type);

    public AuditOperationDefinition? Find(string action, string resourceType) =>
        _definitions.GetValueOrDefault((action, resourceType));

    private static void Validate(AuditVisibilityRequirement requirement)
    {
        if (requirement.CapabilityKeys.Any(key => !CapabilityCatalog.IsKnown(key)))
        {
            throw new ArgumentException(
                "Audit visibility requirements must use known capabilities.",
                nameof(requirement)
            );
        }
    }
}
