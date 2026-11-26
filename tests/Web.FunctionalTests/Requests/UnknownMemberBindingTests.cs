using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Web.FunctionalTests.Requests;

/// <summary>An unknown request member is a 400: a misspelled optional member must not be dropped.</summary>
public sealed class UnknownMemberBindingTests
{
    private static JsonSerializerOptions AppOptions =>
        SharedWebHost
            .Factory.Services.GetRequiredService<IOptions<JsonOptions>>()
            .Value.SerializerOptions;

    [Test]
    public void TheAppShouldRejectUnknownMembersUnlessATypeOptsOut()
    {
        AppOptions.UnmappedMemberHandling.ShouldBe(JsonUnmappedMemberHandling.Disallow);

        // An opt-out would reopen the silent-drop case for that request.
        typeof(UpdateRoomRequest)
            .Assembly.GetTypes()
            .Where(type =>
                type.Namespace == typeof(UpdateRoomRequest).Namespace
                && type.GetCustomAttribute<JsonUnmappedMemberHandlingAttribute>() is not null
            )
            .Select(type => type.Name)
            .ShouldBeEmpty();
    }

    [Test]
    public void AMisspelledOptionalMemberShouldFailInsteadOfClearingTheValue()
    {
        const string Valid =
            "\"typeLabel\":\"Studio\",\"currentRentalAmount\":\"1\",\"capacity\":1,\"version\":1";

        JsonSerializer.Deserialize<UpdateRoomRequest>($"{{{Valid}}}", AppOptions).ShouldNotBeNull();
        Should.Throw<JsonException>(() =>
            JsonSerializer.Deserialize<UpdateRoomRequest>($"{{{Valid},\"areaa\":25}}", AppOptions)
        );
    }

    [Test]
    public void IdentityRequestsShouldStillBindTheirOwnMembers()
    {
        JsonSerializer
            .Deserialize<LoginRequest>("{\"email\":\"a@b.c\",\"password\":\"x\"}", AppOptions)!
            .Email.ShouldBe("a@b.c");
        JsonSerializer
            .Deserialize<RefreshRequest>("{\"refreshToken\":\"token\"}", AppOptions)!
            .RefreshToken.ShouldBe("token");
    }

    [Test]
    public async Task AnUnknownMemberShouldReturnTheSafeValidationProblem()
    {
        using var client = SharedWebHost.Factory.CreateClient(
            new() { BaseAddress = new Uri("https://localhost") }
        );
        using var content = new StringContent(
            "{\"email\":\"a@b.c\",\"password\":\"x\",\"unknownMember\":1}",
            Encoding.UTF8,
            "application/json"
        );

        using var response = await client.PostAsync("/api/v1/users/login", content);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        JsonNode.Parse(body)!["code"]!.GetValue<string>().ShouldBe("validation_failed");
        body.ShouldNotContain("unknownMember");
    }
}
