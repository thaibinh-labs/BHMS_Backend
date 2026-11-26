using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using BHMS_Backend.Web.Contracts;

namespace BHMS_Backend.Web.FunctionalTests.Requests;

/// <summary>Omitting a non-nullable request member is a 400, never a silent default.</summary>
public sealed class RequestBindingContractTests
{
    private static readonly JsonSerializerOptions s_web = new(JsonSerializerDefaults.Web);

    [Test]
    public void EveryNonNullableRequestMemberShouldBeJsonRequired()
    {
        var nullability = new NullabilityInfoContext();
        var requests = typeof(UpdateRoomRequest)
            .Assembly.GetTypes()
            .Where(type =>
                type.Namespace == typeof(UpdateRoomRequest).Namespace
                && (
                    type.Name.EndsWith("Request", StringComparison.Ordinal)
                        && !type.Name.StartsWith("Search", StringComparison.Ordinal)
                    || type == typeof(PropertyAccessAssignmentContract)
                )
            )
            .ToArray();
        requests.ShouldNotBeEmpty();

        var missing = requests
            .SelectMany(type =>
                type.GetConstructors()
                    .Single()
                    .GetParameters()
                    .Where(parameter => !parameter.HasDefaultValue)
                    .Where(parameter =>
                        Nullable.GetUnderlyingType(parameter.ParameterType) is null
                        && nullability.Create(parameter).WriteState != NullabilityState.Nullable
                    )
                    .Where(parameter =>
                        type.GetProperty(parameter.Name!)!
                            .GetCustomAttribute<JsonRequiredAttribute>()
                            is null
                    )
                    .Select(parameter => $"{type.Name}.{parameter.Name}")
            )
            .ToArray();

        missing.ShouldBeEmpty();
    }

    [Test]
    public void OmittedVersionShouldFailBinding() =>
        Should.Throw<JsonException>(() =>
            JsonSerializer.Deserialize<UpdatePropertyRequest>(
                "{\"name\":\"Name\",\"address\":null,\"description\":null}",
                s_web
            )
        );

    [Test]
    public void OmittedBooleanShouldFailBindingInsteadOfDemotingAnOwner() =>
        Should.Throw<JsonException>(() =>
            JsonSerializer.Deserialize<ReplaceUserAccessRequest>(
                $"{{\"accessVersion\":\"{Guid.NewGuid()}\",\"assignments\":[]}}",
                s_web
            )
        );

    [Test]
    public void OmittedNullableMembersShouldStayOptional() =>
        JsonSerializer
            .Deserialize<CreatePropertyRequest>("{\"code\":\"P1\",\"name\":\"Name\"}", s_web)!
            .Address.ShouldBeNull();
}
