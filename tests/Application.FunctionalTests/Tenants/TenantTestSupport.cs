using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.FunctionalTests.Tenants;

internal static class TenantTestSupport
{
    public static string Route(Guid propertyId) => $"/api/v1/properties/{propertyId:D}/tenants";

    /// <summary>Signs in a staff user assigned to one Property and returns a bearer token.</summary>
    public static async Task<string> StaffAsync(
        Guid ownerId,
        string userName,
        Property property,
        string role,
        params string[] extraCapabilities
    )
    {
        var userId = await TestApp.RunAsUserAsync(userName, "Testing1234!", [role]);
        await HierarchyTestSupport.AssignAsync(ownerId, userId, property, role, extraCapabilities);
        return await HierarchyTestSupport.TokenAsync(userId);
    }

    public static Task<HttpResponseMessage> CreateAsync(
        string token,
        Guid propertyId,
        object body,
        string? idempotencyKey = null,
        bool sendKey = true,
        string? route = null
    )
    {
        var request = new HttpRequestMessage(HttpMethod.Post, route ?? Route(propertyId))
        {
            Content = body as HttpContent ?? JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (sendKey)
        {
            request.Headers.TryAddWithoutValidation(
                "Idempotency-Key",
                idempotencyKey ?? Guid.NewGuid().ToString("D")
            );
        }
        return FunctionalTestSetup.Client.SendAsync(request);
    }

    public static async Task<Guid> CreateIdAsync(string token, Guid propertyId, object body)
    {
        using var response = await CreateAsync(token, propertyId, body);
        response.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    public static Task<HttpResponseMessage> UpdateAsync(
        string token,
        Guid propertyId,
        Guid tenantId,
        object body
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Put,
            $"{Route(propertyId)}/{tenantId:D}",
            body
        );

    public static Task<HttpResponseMessage> ScopeSearchAsync(string token, object body) =>
        HierarchyTestSupport.SendAsync(token, HttpMethod.Post, "/api/v1/tenants/search", body);

    public static Task<HttpResponseMessage> SearchAsync(
        string token,
        Guid propertyId,
        object body
    ) =>
        HierarchyTestSupport.SendAsync(token, HttpMethod.Post, Route(propertyId) + "/search", body);

    public static async Task<JsonDocument> SearchJsonAsync(
        string token,
        Guid propertyId,
        object body
    )
    {
        using var response = await SearchAsync(token, propertyId, body);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text);
    }

    public static Task<HttpResponseMessage> GetAsync(
        string token,
        Guid propertyId,
        Guid tenantId
    ) => HierarchyTestSupport.SendAsync(token, HttpMethod.Get, $"{Route(propertyId)}/{tenantId:D}");

    public static async Task<JsonDocument> GetJsonAsync(
        string token,
        Guid propertyId,
        Guid tenantId
    )
    {
        using var response = await GetAsync(token, propertyId, tenantId);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text);
    }

    public static async Task<JsonDocument> ProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code
    )
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(status, text);
        var problem = JsonDocument.Parse(text);
        problem.RootElement.GetProperty("code").GetString().ShouldBe(code);
        return problem;
    }

    public static string[] Names(JsonDocument page) =>
        page
            .RootElement.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("fullName").GetString()!)
            .ToArray();
}
