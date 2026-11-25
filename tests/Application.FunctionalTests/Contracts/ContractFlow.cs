using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.FunctionalTests.Tenants;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Contracts;

/// <summary>Shared arrangement for tests that need a Contract at a given point of its life.</summary>
internal static class ContractFlow
{
    internal const long Agreed = 3_000_000;

    // Thirty days back, so every later day a test needs is still not in the future.
    internal static readonly DateOnly Start = Today.AddDays(-30);

    internal static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    internal sealed record Setup(
        Guid Owner,
        Property Property,
        string Manager,
        string Cashier,
        Guid RoomId
    );

    internal sealed record Pending(Guid ContractId, Guid HolderId, Guid RoommateId, uint Version);

    internal static string Route(Guid propertyId) => $"/api/v1/properties/{propertyId:D}/contracts";

    internal static async Task<Setup> ArrangeAsync(string code, Guid? existingOwner = null)
    {
        var owner = existingOwner ?? await TestApp.RunAsOwnerAsync();
        var property = await HierarchyTestSupport.AddPropertyAsync(code);
        var manager = await StaffAsync(owner, $"{code}-mgr@local", property, Roles.Manager);
        var cashier = await StaffAsync(
            owner,
            $"{code}-csh@local",
            property,
            Roles.CashierAccountant
        );
        return new Setup(
            owner,
            property,
            manager,
            cashier,
            await AddRoomAsync(property.Id, "R101")
        );
    }

    internal static async Task<Guid> AddRoomAsync(Guid propertyId, string code, int capacity = 2)
    {
        var room = Room.Create(
            propertyId,
            null,
            null,
            code,
            "Studio",
            null,
            Money.Create(100),
            capacity,
            RoomStatus.Available
        );
        await TestApp.AddAsync(room);
        return room.Id;
    }

    internal static Task<HttpResponseMessage> SendAsync(
        string token,
        HttpMethod method,
        Setup setup,
        string path,
        object? body = null
    ) => HierarchyTestSupport.SendAsync(token, method, $"{Route(setup.Property.Id)}{path}", body);

    internal static async Task<JsonDocument> ReadAsync(
        HttpResponseMessage response,
        HttpStatusCode expected
    )
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(expected, text);
        return JsonDocument.Parse(text);
    }

    internal static async Task<uint> VersionOfAsync(
        HttpResponseMessage response,
        HttpStatusCode expected = HttpStatusCode.OK
    )
    {
        using var json = await ReadAsync(response, expected);
        return json.RootElement.GetProperty("version").GetUInt32();
    }

    internal static async Task<JsonDocument> DetailAsync(string token, Setup setup, Guid contractId)
    {
        using var response = await SendAsync(token, HttpMethod.Get, setup, $"/{contractId:D}");
        return await ReadAsync(response, HttpStatusCode.OK);
    }

    internal static async Task<uint> CurrentVersionAsync(string token, Setup setup, Guid contractId)
    {
        using var detail = await DetailAsync(token, setup, contractId);
        return detail.RootElement.GetProperty("version").GetUInt32();
    }

    /// <summary>A draft with terms, two planned Occupants and, optionally, the deposit; not submitted.</summary>
    internal static async Task<Pending> DraftAsync(
        Setup setup,
        Guid? roomId = null,
        string holderName = "Nguyễn Văn An",
        string roommateName = "Trần Thị Bình",
        bool withDeposit = true,
        DateOnly? start = null
    )
    {
        var holder = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = holderName, phone = "0901 234 567" }
        );
        var roommate = await CreateIdAsync(
            setup.Manager,
            setup.Property.Id,
            new { fullName = roommateName, phone = "0900 111 222" }
        );
        return await DraftWithAsync(setup, holder, roommate, roomId, withDeposit, start);
    }

    internal static async Task<Pending> DraftWithAsync(
        Setup setup,
        Guid holder,
        Guid roommate,
        Guid? roomId = null,
        bool withDeposit = true,
        DateOnly? start = null,
        bool savePlan = true
    )
    {
        using var created = await TenantTestSupport.CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new
            {
                roomId = roomId ?? setup.RoomId,
                startDate = start ?? Start,
                primaryContractHolderTenantId = holder,
                billingDay = 5,
                chargeStartBasis = "contract_start",
                agreedDepositAmount = Agreed,
            },
            null,
            true,
            Route(setup.Property.Id)
        );
        using var createdJson = await ReadAsync(created, HttpStatusCode.Created);
        var contractId = createdJson.RootElement.GetProperty("id").GetGuid();
        var version = createdJson.RootElement.GetProperty("version").GetUInt32();
        if (savePlan)
        {
            using var saved = await SendAsync(
                setup.Manager,
                HttpMethod.Put,
                setup,
                $"/{contractId:D}/participants",
                new
                {
                    primaryContractHolderTenantId = holder,
                    coTenantIds = Array.Empty<Guid>(),
                    occupants = new[] { new { tenantId = holder }, new { tenantId = roommate } },
                    version,
                }
            );
            version = await VersionOfAsync(saved);
        }
        if (withDeposit)
        {
            using var deposit = await TenantTestSupport.CreateAsync(
                setup.Cashier,
                setup.Property.Id,
                new
                {
                    amount = Agreed,
                    collectedOn = Today,
                    method = "cash",
                    reference = (string?)null,
                },
                null,
                true,
                $"{Route(setup.Property.Id)}/{contractId:D}/deposits"
            );
            deposit.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                await deposit.Content.ReadAsStringAsync()
            );
        }
        return new Pending(contractId, holder, roommate, version);
    }

    internal static async Task<Pending> PendingAsync(
        Setup setup,
        Guid? roomId = null,
        string holderName = "Nguyễn Văn An",
        string roommateName = "Trần Thị Bình",
        bool withDeposit = true,
        DateOnly? start = null
    )
    {
        var draft = await DraftAsync(setup, roomId, holderName, roommateName, withDeposit, start);
        using var submitted = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{draft.ContractId:D}/submit",
            new { version = await CurrentVersionAsync(setup.Manager, setup, draft.ContractId) }
        );
        return draft with { Version = await VersionOfAsync(submitted) };
    }

    /// <summary>Signs and activates; with a move-in day the Room becomes occupied.</summary>
    internal static async Task<Pending> ActiveAsync(
        Setup setup,
        Pending pending,
        DateOnly? moveIn = null
    )
    {
        using var response = await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{pending.ContractId:D}/activate",
            new
            {
                signedOn = Start,
                moveInDate = moveIn,
                version = pending.Version,
            }
        );
        return pending with { Version = await VersionOfAsync(response) };
    }

    internal static async Task<string> RoomStatusAsync(Guid roomId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (
            await db.Rooms.AsNoTracking().SingleAsync(room => room.Id == roomId)
        ).Status.ToCanonicalValue();
    }
}
