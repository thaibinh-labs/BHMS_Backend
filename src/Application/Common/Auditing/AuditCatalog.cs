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
    private readonly FrozenDictionary<Type, AuditEntity> _entities;

    public AuditVisibilityRequirement ActorAccess { get; }

    public AuditFilterOptions Options { get; }

    public AuditCatalog(
        IEnumerable<IAuditDefinitionProvider> providers,
        AuditVisibilityRequirement actorAccess,
        IEnumerable<Type>? commands = null
    )
    {
        Validate(actorAccess);
        ActorAccess = actorAccess;
        var definitions = new Dictionary<(string, string), AuditOperationDefinition>();

        foreach (var definition in providers.SelectMany(provider => provider.Definitions))
        {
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
        _entities = Entities(
            providers.SelectMany(provider => provider.Entities),
            definitions.Values
        );
        var byAction = definitions
            .Values.GroupBy(value => value.Action, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        _commands = (commands ?? [])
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

    /// <summary>The map of an entity type, or null when its changes are not recorded.</summary>
    public AuditEntity? Entity(Type type) => _entities.GetValueOrDefault(type);

    // Every mapped field must be one an operation on that resource records.
    private static FrozenDictionary<Type, AuditEntity> Entities(
        IEnumerable<AuditEntity> maps,
        IEnumerable<AuditOperationDefinition> definitions
    )
    {
        var byType = new Dictionary<Type, AuditEntity>();
        foreach (var map in maps)
        {
            var fields = definitions
                .Where(definition => definition.ResourceType == map.ResourceType)
                .SelectMany(definition => definition.Fields.Keys)
                .ToHashSet(StringComparer.Ordinal);
            if (!byType.TryAdd(map.EntityType, map) || !map.FieldNames.All(fields.Contains))
            {
                throw new ArgumentException(
                    $"Invalid audit entity map: {map.EntityType.Name}.",
                    nameof(maps)
                );
            }
        }
        return byType.ToFrozenDictionary();
    }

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
