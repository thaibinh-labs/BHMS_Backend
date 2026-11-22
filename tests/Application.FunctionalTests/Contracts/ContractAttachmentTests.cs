using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.FunctionalTests.Tenants;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Contracts;

/// <summary>Slice D: up to five private files of 10 MB per Contract (DEC-086, section 14.5).</summary>
public sealed class ContractAttachmentTests : TestBase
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
    private static readonly byte[] s_pdf = [.. "%PDF-1.7\n"u8, .. new byte[300]];

    private static string Route(Guid propertyId) => $"/api/v1/properties/{propertyId:D}/contracts";

    private sealed record Arranged(
        Guid Owner,
        Property Property,
        string Manager,
        string Cashier,
        Guid ContractId
    );

    private static async Task<Arranged> ArrangeAsync(string code)
    {
        var owner = await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync(code);
        var manager = await StaffAsync(owner, $"{code}-mgr@local", property, Roles.Manager);
        var cashier = await StaffAsync(
            owner,
            $"{code}-csh@local",
            property,
            Roles.CashierAccountant
        );
        var room = Room.Create(
            property.Id,
            null,
            null,
            "R1",
            "Studio",
            null,
            Money.Create(100),
            2,
            RoomStatus.Available
        );
        await TestApp.AddAsync(room);
        var holder = await CreateIdAsync(
            manager,
            property.Id,
            new { fullName = "Nguyễn Văn An", phone = "0901 234 567" }
        );
        using var created = await TenantTestSupport.CreateAsync(
            manager,
            property.Id,
            new
            {
                roomId = room.Id,
                startDate = new DateOnly(2026, 12, 1),
                primaryContractHolderTenantId = holder,
                billingDay = 5,
                chargeStartBasis = "contract_start",
                agreedDepositAmount = 0,
            },
            null,
            true,
            Route(property.Id)
        );
        var text = await created.Content.ReadAsStringAsync();
        created.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        return new Arranged(
            owner,
            property,
            manager,
            cashier,
            JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid()
        );
    }

    private static async Task<HttpResponseMessage> UploadAsync(
        string token,
        Arranged setup,
        byte[] bytes,
        string clientContentType = "image/png"
    )
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{Route(setup.Property.Id)}/{setup.ContractId:D}/attachments"
        )
        {
            Content = new ByteArrayContent(bytes),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(clientContentType);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await FunctionalTestSetup.Client.SendAsync(request);
    }

    private static async Task<Guid> UploadOkAsync(string token, Arranged setup, byte[] bytes)
    {
        using var response = await UploadAsync(token, setup, bytes);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        return JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> SendAsync(
        string token,
        HttpMethod method,
        Arranged setup,
        Guid? attachmentId = null
    ) =>
        HierarchyTestSupport.SendAsync(
            token,
            method,
            $"{Route(setup.Property.Id)}/{setup.ContractId:D}/attachments/{attachmentId:D}"
        );

    private static async Task<string[]> KeysAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.ContractAttachments.Select(row => row.BlobKey).ToArrayAsync();
    }

    private static async Task SetStatusAsync(Guid contractId, ContractStatus status)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var contract = await db.Contracts.SingleAsync(row => row.Id == contractId);
        typeof(Contract).GetProperty(nameof(Contract.Status))!.SetValue(contract, status);
        if (status is ContractStatus.Active or ContractStatus.Ended)
        {
            // The database refuses an active Contract without its signed confirmation.
            typeof(Contract)
                .GetProperty(nameof(Contract.SignedOn))!
                .SetValue(contract, contract.StartDate);
            typeof(Contract)
                .GetProperty(nameof(Contract.SignedBy))!
                .SetValue(contract, Guid.NewGuid());
            typeof(Contract)
                .GetProperty(nameof(Contract.SignedAt))!
                .SetValue(contract, DateTimeOffset.UtcNow);
        }
        // The database also ties a closed or cancelled Contract to its reason, actor and time.
        static void Set(Contract contract, string name, object? value) =>
            typeof(Contract).GetProperty(name)!.SetValue(contract, value);
        if (status == ContractStatus.Ended)
        {
            Set(contract, nameof(Contract.ActualEndDate), contract.StartDate);
            Set(contract, nameof(Contract.ClosureReason), "Hết thuê");
            Set(contract, nameof(Contract.ClosedAt), DateTimeOffset.UtcNow);
            Set(contract, nameof(Contract.ClosedBy), Guid.NewGuid());
        }
        if (status == ContractStatus.Cancelled)
        {
            Set(contract, nameof(Contract.CancelReason), "Hủy");
            Set(contract, nameof(Contract.CancelledAt), DateTimeOffset.UtcNow);
            Set(contract, nameof(Contract.CancelledBy), Guid.NewGuid());
        }
        await db.SaveChangesAsync();
    }

    [Test]
    public async Task AddShouldStorePrivatelyDetectTheTypeAndNeverKeepTheNameOrAuditTheContent()
    {
        var setup = await ArrangeAsync("FIL-ADD");

        // The client says PNG; the bytes are a PDF, and the bytes win.
        var id = await UploadOkAsync(setup.Manager, setup, s_pdf);

        using var detail = await Detail(setup.Manager, setup);
        var files = detail.RootElement.GetProperty("attachments");
        files.GetArrayLength().ShouldBe(1);
        files[0].GetProperty("id").GetGuid().ShouldBe(id);
        files[0].GetProperty("contentType").GetString().ShouldBe("application/pdf");
        files[0].GetProperty("size").GetInt64().ShouldBe(s_pdf.Length);
        files[0]
            .EnumerateObject()
            .Select(member => member.Name)
            .ShouldBe(["id", "contentType", "size", "uploadedAt"]);
        var keys = await KeysAsync();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IFileStore>();
        (await store.OpenReadAsync(keys.Single())).ShouldNotBeNull();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.AuditEvents.SingleAsync(item =>
            item.Action == AuditAction.AddContractAttachment
        );
        audit.ChangesJson.ShouldBe("[]");
    }

    [Test]
    public async Task DownloadShouldStreamTheFileAsAnAttachmentToAnyReaderAndHideItElsewhere()
    {
        var setup = await ArrangeAsync("FIL-GET");
        var id = await UploadOkAsync(setup.Manager, setup, s_png);
        var otherProperty = await HierarchyTestSupport.AddPropertyAsync("FIL-GET2");
        var otherManager = await StaffAsync(
            setup.Owner,
            "fil-get2@local",
            otherProperty,
            Roles.Manager
        );

        using var cashier = await SendAsync(setup.Cashier, HttpMethod.Get, setup, id);

        cashier.StatusCode.ShouldBe(HttpStatusCode.OK);
        cashier.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        cashier.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        cashier.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        (await cashier.Content.ReadAsByteArrayAsync()).ShouldBe(s_png);
        using var foreign = await HierarchyTestSupport.SendAsync(
            otherManager,
            HttpMethod.Get,
            $"{Route(otherProperty.Id)}/{setup.ContractId:D}/attachments/{id:D}"
        );
        (await ProblemAsync(foreign, HttpStatusCode.NotFound, "resource_not_found")).Dispose();
        using var missing = await SendAsync(setup.Manager, HttpMethod.Get, setup, Guid.NewGuid());
        (await ProblemAsync(missing, HttpStatusCode.NotFound, "resource_not_found")).Dispose();
    }

    [Test]
    public async Task AddShouldRejectUnsupportedEmptyAndTooLargeFiles()
    {
        var setup = await ArrangeAsync("FIL-BAD");

        using var text = await UploadAsync(
            setup.Manager,
            setup,
            "plain text, not a file"u8.ToArray()
        );
        using var typeProblem = await ProblemAsync(
            text,
            HttpStatusCode.BadRequest,
            "validation_failed"
        );
        typeProblem.RootElement.GetProperty("errors").ToString().ShouldContain("File");
        using var empty = await UploadAsync(setup.Manager, setup, []);
        (await ProblemAsync(empty, HttpStatusCode.BadRequest, "validation_failed")).Dispose();
        var tooLarge = new byte[ContractAttachment.MaxSize + 1];
        s_png.CopyTo(tooLarge, 0);
        using var large = await UploadAsync(setup.Manager, setup, tooLarge);
        (await ProblemAsync(large, HttpStatusCode.BadRequest, "validation_failed")).Dispose();

        // Exactly ten megabytes is fine.
        var limit = new byte[ContractAttachment.MaxSize];
        s_png.CopyTo(limit, 0);
        await UploadOkAsync(setup.Manager, setup, limit);
        (await KeysAsync()).Length.ShouldBe(1);
    }

    [Test]
    public async Task AContractShouldHoldFiveFilesAndARemovalMakesRoomForAnother()
    {
        var setup = await ArrangeAsync("FIL-MAX");
        var ids = new List<Guid>();
        for (var index = 0; index < ContractAttachment.MaxPerContract; index++)
        {
            ids.Add(await UploadOkAsync(setup.Manager, setup, s_png));
        }

        using var sixth = await UploadAsync(setup.Manager, setup, s_png);
        (await ProblemAsync(sixth, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
        (await KeysAsync()).Length.ShouldBe(5);

        using var removed = await SendAsync(setup.Manager, HttpMethod.Delete, setup, ids[0]);
        removed.StatusCode.ShouldBe(HttpStatusCode.OK);
        await UploadOkAsync(setup.Manager, setup, s_pdf);
        (await KeysAsync()).Length.ShouldBe(5);
    }

    [Test]
    public async Task RemoveShouldDeleteTheRowAndTheStoredFile()
    {
        var setup = await ArrangeAsync("FIL-DEL");
        var id = await UploadOkAsync(setup.Manager, setup, s_png);
        var key = (await KeysAsync()).Single();

        using var response = await SendAsync(setup.Manager, HttpMethod.Delete, setup, id);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await KeysAsync()).ShouldBeEmpty();
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IFileStore>();
        (await store.OpenReadAsync(key)).ShouldBeNull();
        using var again = await SendAsync(setup.Manager, HttpMethod.Delete, setup, id);
        (await ProblemAsync(again, HttpStatusCode.NotFound, "resource_not_found")).Dispose();
    }

    [Test]
    public async Task ACashierShouldReadButNeverWriteFiles()
    {
        var setup = await ArrangeAsync("FIL-CSH");
        var id = await UploadOkAsync(setup.Manager, setup, s_png);

        using var upload = await UploadAsync(setup.Cashier, setup, s_png);
        upload.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var remove = await SendAsync(setup.Cashier, HttpMethod.Delete, setup, id);
        remove.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var detail = await Detail(setup.Cashier, setup);
        detail.RootElement.GetProperty("attachments").GetArrayLength().ShouldBe(1);
        (await KeysAsync()).Length.ShouldBe(1);
    }

    [TestCase(ContractStatus.PendingSignature, true)]
    [TestCase(ContractStatus.Active, true)]
    [TestCase(ContractStatus.Ended, false)]
    [TestCase(ContractStatus.Cancelled, false)]
    public async Task FilesShouldChangeOnlyWhileTheContractIsNotFinished(
        ContractStatus status,
        bool allowed
    )
    {
        var setup = await ArrangeAsync($"FIL-{status.ToString().ToUpperInvariant()[..4]}");
        var existing = await UploadOkAsync(setup.Manager, setup, s_png);
        await SetStatusAsync(setup.ContractId, status);

        // Reading stays open in every status; read first, because a removal deletes the file.
        using var read = await SendAsync(setup.Manager, HttpMethod.Get, setup, existing);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var add = await UploadAsync(setup.Manager, setup, s_png);
        using var remove = await SendAsync(setup.Manager, HttpMethod.Delete, setup, existing);

        if (allowed)
        {
            add.StatusCode.ShouldBe(HttpStatusCode.Created);
            remove.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        else
        {
            (await ProblemAsync(add, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
            (await ProblemAsync(remove, HttpStatusCode.Conflict, "lifecycle_conflict")).Dispose();
            (await KeysAsync()).Length.ShouldBe(1);
        }
    }

    private static async Task<JsonDocument> Detail(string token, Arranged setup)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Get,
            $"{Route(setup.Property.Id)}/{setup.ContractId:D}"
        );
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return JsonDocument.Parse(text);
    }
}
