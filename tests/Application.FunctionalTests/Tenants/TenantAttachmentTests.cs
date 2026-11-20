using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Tenants;

/// <summary>Identity-document attachments, DEC-083 and DEC-084.</summary>
public sealed class TenantAttachmentTests : TestBase
{
    private static readonly byte[] s_png =
    [
        0x89,
        0x50,
        0x4E,
        0x47,
        0x0D,
        0x0A,
        0x1A,
        0x0A,
        .. new byte[200],
    ];
    private static readonly byte[] s_jpeg = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[300]];

    private static string Path(Guid propertyId, Guid tenantId, string side) =>
        $"{Route(propertyId)}/{tenantId:D}/attachments/{side}";

    private static async Task<HttpResponseMessage> UploadAsync(
        string token,
        Guid propertyId,
        Guid tenantId,
        string side,
        byte[] bytes,
        uint version,
        string clientContentType = "image/png"
    )
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(version.ToString()), "version");
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(clientContentType);
        form.Add(file, "file", "scan.png");
        using var request = new HttpRequestMessage(HttpMethod.Put, Path(propertyId, tenantId, side))
        {
            Content = form,
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await FunctionalTestSetup.Client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> RemoveAsync(
        string token,
        Guid propertyId,
        Guid tenantId,
        string side,
        uint version
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Delete,
            $"{Path(propertyId, tenantId, side)}?version={version}"
        );

    private static Task<HttpResponseMessage> DownloadAsync(
        string token,
        Guid propertyId,
        Guid tenantId,
        string side
    ) => HierarchyTestSupport.SendAsync(token, HttpMethod.Get, Path(propertyId, tenantId, side));

    private static async Task<uint> VersionAsync(string token, Guid propertyId, Guid id)
    {
        using var detail = await GetJsonAsync(token, propertyId, id);
        return detail.RootElement.GetProperty("version").GetUInt32();
    }

    private static async Task<uint> NextVersionAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        using var body = JsonDocument.Parse(text);

        return body.RootElement.GetProperty("version").GetUInt32();
    }

    private static object WithDocument(string name = "Nguyễn Văn An") =>
        new { fullName = name, identityDocument = new { type = "CCCD", number = "079099000123" } };

    private sealed record Setup(Guid Owner, Property Property, string Manager, Guid Tenant);

    private static async Task<Setup> NewTenantAsync(
        string code,
        object? body = null,
        Guid? existingOwner = null
    )
    {
        var owner = existingOwner ?? await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync(code);
        var manager = await StaffAsync(
            owner,
            $"{code.ToLowerInvariant()}@local",
            property,
            Roles.Manager
        );
        var id = await CreateIdAsync(manager, property.Id, body ?? WithDocument());

        return new Setup(owner, property, manager, id);
    }

    [Test]
    public async Task AFileShouldBeStoredListedDownloadedAndAuditedWithoutItsContent()
    {
        var setup = await NewTenantAsync("ATT-A");
        var version = await VersionAsync(setup.Manager, setup.Property.Id, setup.Tenant);

        // The client says PDF, the bytes say PNG: the bytes win.
        using var uploaded = await UploadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "front",
            s_png,
            version,
            "application/pdf"
        );

        (await NextVersionAsync(uploaded)).ShouldNotBe(version);
        using var detail = await GetJsonAsync(setup.Manager, setup.Property.Id, setup.Tenant);
        var attachments = detail.RootElement.GetProperty("attachments");
        attachments.GetArrayLength().ShouldBe(1);
        attachments[0].GetProperty("side").GetString().ShouldBe("front");
        attachments[0].GetProperty("contentType").GetString().ShouldBe("image/png");
        attachments[0].GetProperty("size").GetInt64().ShouldBe(s_png.Length);

        using var download = await DownloadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "front"
        );
        download.StatusCode.ShouldBe(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        download.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        download.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        download.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await download.Content.ReadAsByteArrayAsync()).ShouldBe(s_png);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.SetTenantAttachment
        );
        audit.Outcome.ShouldBe(AuditOutcome.Succeeded);
        audit.PropertyId.ShouldBe(setup.Property.Id);
        audit.ChangesJson.ShouldContain("front");
        audit.ChangesJson.ShouldNotContain("png");
        audit.ChangesJson.ShouldNotContain("scan");
    }

    [Test]
    public async Task ReplacingASideShouldKeepOneRowAndDeleteTheOldFile()
    {
        var setup = await NewTenantAsync("ATT-R");
        using var first = await UploadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "front",
            s_png,
            await VersionAsync(setup.Manager, setup.Property.Id, setup.Tenant)
        );
        var version = await NextVersionAsync(first);
        string oldKey;
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            oldKey = (await db.TenantAttachments.SingleAsync()).BlobKey;
        }

        using var second = await UploadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "front",
            s_jpeg,
            version
        );

        await NextVersionAsync(second);
        using var scopeAfter = FunctionalTestSetup.ScopeFactory.CreateScope();
        var after = scopeAfter.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var row = await after.TenantAttachments.SingleAsync();
        row.ContentType.ShouldBe("image/jpeg");
        row.BlobKey.ShouldNotBe(oldKey);
        var store = scopeAfter.ServiceProvider.GetRequiredService<ITenantFileStore>();
        (await store.OpenReadAsync(oldKey)).ShouldBeNull();
        (await store.OpenReadAsync(row.BlobKey)).ShouldNotBeNull();
    }

    [Test]
    public async Task RemovingASideShouldDeleteItsFileAndAMissingSideShouldBeNotFound()
    {
        var setup = await NewTenantAsync("ATT-D");
        var version = await VersionAsync(setup.Manager, setup.Property.Id, setup.Tenant);
        using var front = await UploadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "front",
            s_png,
            version
        );
        using var back = await UploadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "back",
            s_jpeg,
            await NextVersionAsync(front)
        );
        version = await NextVersionAsync(back);
        string key;
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            key = (await db.TenantAttachments.SingleAsync(item => item.Side == "back")).BlobKey;
        }

        using var removed = await RemoveAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "back",
            version
        );

        await NextVersionAsync(removed);
        using var again = await RemoveAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "back",
            await VersionAsync(setup.Manager, setup.Property.Id, setup.Tenant)
        );
        await ProblemAsync(again, HttpStatusCode.NotFound, "resource_not_found");
        using var gone = await DownloadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "back"
        );
        await ProblemAsync(gone, HttpStatusCode.NotFound, "resource_not_found");
        using var scopeAfter = FunctionalTestSetup.ScopeFactory.CreateScope();
        var store = scopeAfter.ServiceProvider.GetRequiredService<ITenantFileStore>();
        (await store.OpenReadAsync(key)).ShouldBeNull();
        using var detail = await GetJsonAsync(setup.Manager, setup.Property.Id, setup.Tenant);
        detail
            .RootElement.GetProperty("attachments")
            .EnumerateArray()
            .Select(item => item.GetProperty("side").GetString())
            .ShouldBe(["front"]);
    }

    [Test]
    public async Task EmptyOversizedAndUnsupportedFilesAndUnknownSidesShouldBeRejected()
    {
        var setup = await NewTenantAsync("ATT-V");
        var version = await VersionAsync(setup.Manager, setup.Property.Id, setup.Tenant);
        var oversized = new byte[5 * 1024 * 1024 + 1];
        s_png.CopyTo(oversized, 0);

        foreach (
            var (side, bytes) in new[]
            {
                ("front", Array.Empty<byte>()),
                ("front", oversized),
                ("front", "<html><script>alert(1)</script></html>"u8.ToArray()),
                ("middle", s_png),
            }
        )
        {
            using var response = await UploadAsync(
                setup.Manager,
                setup.Property.Id,
                setup.Tenant,
                side,
                bytes,
                version
            );
            await ProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
        }

        using var exactly = await UploadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "front",
            oversized[..(5 * 1024 * 1024)],
            version
        );
        await NextVersionAsync(exactly);
    }

    [Test]
    public async Task ATenantWithoutADocumentCannotHaveFilesAndAStaleVersionIsRejected()
    {
        var plain = await NewTenantAsync("ATT-N", new { fullName = "Không giấy tờ" });
        var version = await VersionAsync(plain.Manager, plain.Property.Id, plain.Tenant);

        using var noDocument = await UploadAsync(
            plain.Manager,
            plain.Property.Id,
            plain.Tenant,
            "front",
            s_png,
            version
        );
        await ProblemAsync(noDocument, HttpStatusCode.Conflict, "lifecycle_conflict");

        var withDocument = await NewTenantAsync("ATT-S", existingOwner: plain.Owner);
        using var stale = await UploadAsync(
            withDocument.Manager,
            withDocument.Property.Id,
            withDocument.Tenant,
            "front",
            s_png,
            version + 5
        );
        await ProblemAsync(stale, HttpStatusCode.Conflict, "concurrency_conflict");
    }

    [Test]
    public async Task FilesNeedSensitiveReadAndAreHiddenWithoutIt()
    {
        var setup = await NewTenantAsync("ATT-P");
        var clerk = await StaffAsync(
            setup.Owner,
            "att-p-clerk@local",
            setup.Property,
            Roles.CashierAccountant,
            Capabilities.TenantManage
        );
        var version = await VersionAsync(setup.Manager, setup.Property.Id, setup.Tenant);
        using var stored = await UploadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "front",
            s_png,
            version
        );
        version = await NextVersionAsync(stored);

        using var write = await UploadAsync(
            clerk,
            setup.Property.Id,
            setup.Tenant,
            "back",
            s_png,
            version
        );
        await ProblemAsync(write, HttpStatusCode.Forbidden, "forbidden");
        using var remove = await RemoveAsync(
            clerk,
            setup.Property.Id,
            setup.Tenant,
            "front",
            version
        );
        await ProblemAsync(remove, HttpStatusCode.Forbidden, "forbidden");
        using var read = await DownloadAsync(clerk, setup.Property.Id, setup.Tenant, "front");
        await ProblemAsync(read, HttpStatusCode.Forbidden, "forbidden");
        using var detail = await GetJsonAsync(clerk, setup.Property.Id, setup.Tenant);
        detail.RootElement.TryGetProperty("attachments", out _).ShouldBeFalse();
    }

    [Test]
    public async Task OnlyTheOwnerMayWriteFilesOfASharedTenant()
    {
        var setup = await NewTenantAsync("ATT-H");
        var other = await HierarchyTestSupport.AddPropertyAsync("ATT-H2");
        var ownerToken = await HierarchyTestSupport.TokenAsync(setup.Owner);
        var version = await VersionAsync(setup.Manager, setup.Property.Id, setup.Tenant);
        using var linked = await HierarchyTestSupport.SendAsync(
            ownerToken,
            HttpMethod.Post,
            $"{Route(other.Id)}/{setup.Tenant:D}/link",
            new { version }
        );
        version = await NextVersionAsync(linked);

        using var staff = await UploadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "front",
            s_png,
            version
        );
        await ProblemAsync(staff, HttpStatusCode.Forbidden, "forbidden");
        using var byOwner = await UploadAsync(
            ownerToken,
            setup.Property.Id,
            setup.Tenant,
            "front",
            s_png,
            version
        );
        await NextVersionAsync(byOwner);
    }

    [Test]
    public async Task ATenantAtAnotherPropertyShouldReturnNotFound()
    {
        var setup = await NewTenantAsync("ATT-X");
        var other = await HierarchyTestSupport.AddPropertyAsync("ATT-X2");
        var outsider = await StaffAsync(setup.Owner, "att-xo@local", other, Roles.Manager);

        using var upload = await UploadAsync(outsider, other.Id, setup.Tenant, "front", s_png, 1);
        await ProblemAsync(upload, HttpStatusCode.NotFound, "resource_not_found");
        using var download = await DownloadAsync(outsider, other.Id, setup.Tenant, "front");
        await ProblemAsync(download, HttpStatusCode.NotFound, "resource_not_found");
    }

    private static object Profile(string fullName, string? number, uint version) =>
        new
        {
            fullName,
            phone = (string?)null,
            email = (string?)null,
            gender = (string?)null,
            dateOfBirth = (string?)null,
            permanentAddress = (string?)null,
            occupation = (string?)null,
            workplaceOrSchool = (string?)null,
            note = (string?)null,
            emergencyContact = (object?)null,
            identityDocument = number is null ? null : new { type = "CCCD", number },
            version,
            reason = "Cập nhật hồ sơ",
        };

    private static async Task<(uint Version, List<string> Keys)> WithTwoFilesAsync(Setup setup)
    {
        using var front = await UploadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "front",
            s_png,
            await VersionAsync(setup.Manager, setup.Property.Id, setup.Tenant)
        );
        using var back = await UploadAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            "back",
            s_jpeg,
            await NextVersionAsync(front)
        );
        var version = await NextVersionAsync(back);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var keys = await db.TenantAttachments.Select(item => item.BlobKey).ToListAsync();

        return (version, keys);
    }

    [TestCase("079099000999")]
    [TestCase(null)]
    public async Task ChangingOrRemovingTheDocumentShouldDeleteBothFiles(string? number)
    {
        var setup = await NewTenantAsync("ATT-C");
        var (version, keys) = await WithTwoFilesAsync(setup);

        using var response = await UpdateAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            Profile("Nguyễn Văn An", number, version)
        );

        await NextVersionAsync(response);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.TenantAttachments.CountAsync()).ShouldBe(0);
        var store = scope.ServiceProvider.GetRequiredService<ITenantFileStore>();
        foreach (var key in keys)
        {
            (await store.OpenReadAsync(key)).ShouldBeNull();
        }
    }

    [Test]
    public async Task EditingOtherFieldsOrOnlyTheCaseOfTheNumberShouldKeepTheFiles()
    {
        var setup = await NewTenantAsync("ATT-K");
        var (version, keys) = await WithTwoFilesAsync(setup);

        using var renamed = await UpdateAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            Profile("Nguyễn Văn Bình", "079099000123", version)
        );
        version = await NextVersionAsync(renamed);
        using var recased = await UpdateAsync(
            setup.Manager,
            setup.Property.Id,
            setup.Tenant,
            Profile("Nguyễn Văn Bình", " 079099000123 ", version)
        );
        await NextVersionAsync(recased);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        (await db.TenantAttachments.CountAsync()).ShouldBe(2);
        var store = scope.ServiceProvider.GetRequiredService<ITenantFileStore>();
        foreach (var key in keys)
        {
            (await store.OpenReadAsync(key)).ShouldNotBeNull();
        }
    }
}
