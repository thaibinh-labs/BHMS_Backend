using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Billing.Charges.Commands.FinalizeBillingPeriod;
using BHMS_Backend.Application.Billing.Charges.Commands.FinalizeContractCharges;
using BHMS_Backend.Application.Billing.Charges.Commands.RecordServiceUsage;
using BHMS_Backend.Application.Billing.Readings.Commands.CorrectMeterReading;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Infrastructure.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Billing.BillingTestSupport;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

/// <summary>Charges of last month, so its whole reading window is already in the past.</summary>
public sealed class ChargeTests : TestBase
{
    private static readonly DateOnly s_today = ContractFlow.Today;
    private static readonly DateOnly s_lastStart = new DateOnly(
        s_today.Year,
        s_today.Month,
        1
    ).AddMonths(-1);
    private static readonly DateOnly s_lastEnd = s_lastStart.AddMonths(1).AddDays(-1);

    private sealed record Arranged(
        ContractFlow.Setup Setup,
        Guid ContractId,
        Guid Meter,
        Guid Internet,
        Guid Laundry,
        Guid PeriodId
    );

    private static string Period(Arranged arranged) =>
        $"/api/v1/properties/{arranged.Setup.Property.Id:D}/billing-periods/{arranged.PeriodId:D}";

    private static async Task<Arranged> ArrangeAsync(string code)
    {
        var setup = await ContractFlow.ArrangeAsync(code);
        var month = $"{s_lastStart:yyyy-MM}";
        await PricedServiceAsync(
            setup,
            "DIEN",
            "electricity",
            month,
            new { method = "metered_room", unitPrice = 3500 }
        );
        var internet = await PricedServiceAsync(
            setup,
            "NET",
            "other",
            month,
            new { method = "fixed_per_room", fixedAmount = 100_000 }
        );
        var laundry = await PricedServiceAsync(
            setup,
            "GIAT",
            "other",
            month,
            new { method = "quantity", unitPrice = 20_000 }
        );
        // The Contract covers the whole of last month whatever today is.
        var active = await ContractFlow.ActiveAsync(
            setup,
            await ContractFlow.PendingAsync(setup, start: s_lastStart),
            s_lastStart
        );
        Guid meter;
        using (
            var created = await CreateAsync(
                setup.Manager,
                setup.Property.Id,
                new
                {
                    roomId = setup.RoomId,
                    code = "E-1",
                    utility = "electricity",
                    initialReadingDate = s_lastStart.AddDays(-1),
                    initialReadingValue = 100,
                },
                route: $"/api/v1/properties/{setup.Property.Id:D}/meters"
            )
        )
        {
            meter = (await ReadAsync(created, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        }
        Guid period;
        using (
            var opened = await CreateAsync(
                setup.Manager,
                setup.Property.Id,
                new { startDate = s_lastStart },
                route: $"/api/v1/properties/{setup.Property.Id:D}/billing-periods"
            )
        )
        {
            period = (await ReadAsync(opened, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        }
        return new Arranged(setup, active.ContractId, meter, internet, laundry, period);
    }

    private static async Task<JsonElement> ChargesAsync(Arranged arranged)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Cashier,
            HttpMethod.Get,
            $"{Period(arranged)}/charges"
        );
        return (await ReadAsync(response, HttpStatusCode.OK))
            .GetProperty("contracts")
            .EnumerateArray()
            .Single();
    }

    private static Task<HttpResponseMessage> UsageAsync(Arranged arranged, long quantity) =>
        HierarchyTestSupport.SendAsync(
            arranged.Setup.Manager,
            HttpMethod.Post,
            $"{Period(arranged)}/usages",
            new
            {
                contractId = arranged.ContractId,
                serviceId = arranged.Laundry,
                quantity,
            }
        );

    private static JsonElement ChargeOf(JsonElement contract, string code) =>
        contract
            .GetProperty("charges")
            .EnumerateArray()
            .Single(charge => charge.GetProperty("serviceCode").GetString() == code);

    [Test]
    public async Task ThePreviewShouldPriceEachServiceAndListWhatIsMissing()
    {
        var arranged = await ArrangeAsync("CHG-PRE");

        var before = await ChargesAsync(arranged);
        before
            .GetProperty("blockers")
            .EnumerateArray()
            .ShouldHaveSingleItem()
            .GetProperty("code")
            .GetString()
            .ShouldBe("missing_reading");

        using (
            var reading = await HierarchyTestSupport.SendAsync(
                arranged.Setup.Manager,
                HttpMethod.Post,
                $"{Period(arranged)}/readings",
                new
                {
                    readings = new[]
                    {
                        new
                        {
                            meterId = arranged.Meter,
                            readingDate = s_lastEnd,
                            value = 145,
                        },
                    },
                }
            )
        )
        {
            await ReadAsync(reading, HttpStatusCode.OK);
        }
        Guid usageId;
        using (var usage = await UsageAsync(arranged, 3))
        {
            usageId = (await ReadAsync(usage, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        }
        using (var twice = await UsageAsync(arranged, 4))
        {
            await ProblemAsync(twice, HttpStatusCode.Conflict, "duplicate_resource");
        }
        using (
            var corrected = await HierarchyTestSupport.SendAsync(
                arranged.Setup.Manager,
                HttpMethod.Post,
                $"{Period(arranged)}/usages/{usageId:D}/correct",
                new { quantity = 2, reason = "Ghi nhầm" }
            )
        )
        {
            await ReadAsync(corrected, HttpStatusCode.Created);
        }

        var contract = await ChargesAsync(arranged);
        contract.GetProperty("blockers").GetArrayLength().ShouldBe(0);
        contract.GetProperty("actualEndDate").ValueKind.ShouldBe(JsonValueKind.Null);
        // Only the correction is official, and its id is what a next correction needs.
        var official = contract.GetProperty("usages").EnumerateArray().ShouldHaveSingleItem();
        official.GetProperty("id").GetGuid().ShouldNotBe(usageId);
        official.GetProperty("quantity").GetInt64().ShouldBe(2);
        var electricity = ChargeOf(contract, "DIEN");
        electricity.GetProperty("quantity").GetInt64().ShouldBe(45);
        electricity.GetProperty("amount").GetInt64().ShouldBe(45 * 3500);
        ChargeOf(contract, "GIAT").GetProperty("amount").GetInt64().ShouldBe(2 * 20_000);
        var days = s_lastEnd.AddDays(1).DayNumber - s_lastStart.DayNumber;
        var internet = ChargeOf(contract, "NET");
        internet.GetProperty("chargeableDays").GetInt32().ShouldBe(days);
        internet
            .GetProperty("amount")
            .GetInt64()
            .ShouldBe(
                (long)
                    decimal.Round(
                        100_000m * days / DateTime.DaysInMonth(s_lastStart.Year, s_lastStart.Month),
                        MidpointRounding.AwayFromZero
                    )
            );
    }

    [Test]
    public async Task UsageShouldOnlyGoToQuantityServicesOfAnOpenPeriod()
    {
        var arranged = await ArrangeAsync("CHG-USE");

        using var electricity = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Manager,
            HttpMethod.Post,
            $"{Period(arranged)}/usages",
            new
            {
                contractId = arranged.ContractId,
                serviceId = (await ServiceIdAsync(arranged, "DIEN")),
                quantity = 1,
            }
        );
        await ProblemAsync(electricity, HttpStatusCode.BadRequest, "validation_failed");
        using var cashier = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Cashier,
            HttpMethod.Post,
            $"{Period(arranged)}/usages",
            new
            {
                contractId = arranged.ContractId,
                serviceId = arranged.Laundry,
                quantity = 1,
            }
        );
        cashier.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task RecordReadingAsync(Arranged arranged, long value)
    {
        using var reading = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Manager,
            HttpMethod.Post,
            $"{Period(arranged)}/readings",
            new
            {
                readings = new[]
                {
                    new
                    {
                        meterId = arranged.Meter,
                        readingDate = s_lastEnd,
                        value,
                    },
                },
            }
        );
        (await ReadAsync(reading, HttpStatusCode.OK))
            .GetProperty("rejected")
            .GetArrayLength()
            .ShouldBe(0);
    }

    private static async Task<uint> PeriodVersionAsync(Arranged arranged)
    {
        using var list = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Manager,
            HttpMethod.Get,
            $"/api/v1/properties/{arranged.Setup.Property.Id:D}/billing-periods"
        );
        return (await ReadAsync(list, HttpStatusCode.OK))
            .GetProperty("items")
            .EnumerateArray()
            .Single(item => item.GetProperty("id").GetGuid() == arranged.PeriodId)
            .GetProperty("version")
            .GetUInt32();
    }

    private static async Task<HttpResponseMessage> FinalizeAsync(Arranged arranged) =>
        await HierarchyTestSupport.SendAsync(
            arranged.Setup.Manager,
            HttpMethod.Post,
            $"{Period(arranged)}/finalize",
            new { version = await PeriodVersionAsync(arranged) }
        );

    private static async Task<JsonElement[]> FinalizedAsync(Arranged arranged)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Cashier,
            HttpMethod.Get,
            $"/api/v1/properties/{arranged.Setup.Property.Id:D}/finalized-charges?billingPeriodId={arranged.PeriodId:D}"
        );
        return [.. (await ReadAsync(response, HttpStatusCode.OK)).EnumerateArray()];
    }

    [Test]
    public async Task ABlockedPeriodShouldStayOpen()
    {
        var arranged = await ArrangeAsync("CHG-BLK");

        using var blocked = await FinalizeAsync(arranged);

        await ProblemAsync(blocked, HttpStatusCode.Conflict, "lifecycle_conflict");
        (await FinalizedAsync(arranged)).ShouldBeEmpty();
        (await ChargesAsync(arranged)).GetProperty("finalized").GetBoolean().ShouldBeFalse();
    }

    [Test]
    public async Task FinalizingThePeriodShouldStoreTheChargesAndLockWhatTheyUsed()
    {
        var arranged = await ArrangeAsync("CHG-FIN");
        await RecordReadingAsync(arranged, 145);

        using (var finalized = await FinalizeAsync(arranged))
        {
            var body = await ReadAsync(finalized, HttpStatusCode.OK);
            body.GetProperty("status").GetString().ShouldBe("finalized");
            body.GetProperty("contracts")[0].GetProperty("finalized").GetBoolean().ShouldBeTrue();
        }
        var stored = await FinalizedAsync(arranged);
        stored.Length.ShouldBe(3);
        var electricity = stored.Single(item =>
            item.GetProperty("charge").GetProperty("serviceCode").GetString() == "DIEN"
        );
        electricity.GetProperty("charge").GetProperty("amount").GetInt64().ShouldBe(45 * 3500);
        electricity.GetProperty("charge").GetProperty("segments").GetArrayLength().ShouldBe(1);

        // Nothing the charges used may change any more.
        using (
            var reading = await HierarchyTestSupport.SendAsync(
                arranged.Setup.Manager,
                HttpMethod.Post,
                $"{Period(arranged)}/readings",
                new
                {
                    readings = new[]
                    {
                        new
                        {
                            meterId = arranged.Meter,
                            readingDate = s_lastEnd,
                            value = 150,
                        },
                    },
                }
            )
        )
        {
            await ProblemAsync(reading, HttpStatusCode.Conflict, "lifecycle_conflict");
        }
        using (var usage = await UsageAsync(arranged, 1))
        {
            await ProblemAsync(usage, HttpStatusCode.Conflict, "lifecycle_conflict");
        }
        var serviceId = await ServiceIdAsync(arranged, "DIEN");
        var versionId = electricity.GetProperty("charge").GetProperty("versionId").GetGuid();
        using (
            var cancel = await HierarchyTestSupport.SendAsync(
                arranged.Setup.Manager,
                HttpMethod.Post,
                $"/api/v1/properties/{arranged.Setup.Property.Id:D}/services/{serviceId:D}/versions/{versionId:D}/cancel",
                new { reason = "Sai giá", version = 1 }
            )
        )
        {
            cancel.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        }
        using (
            var assign = await HierarchyTestSupport.SendAsync(
                arranged.Setup.Manager,
                HttpMethod.Post,
                $"/api/v1/properties/{arranged.Setup.Property.Id:D}/contracts/{arranged.ContractId:D}/services",
                new
                {
                    serviceId,
                    startMonth = $"{s_lastStart:yyyy-MM}",
                    choice = "not_applicable",
                    reason = "Không dùng điện",
                }
            )
        )
        {
            await ProblemAsync(assign, HttpStatusCode.Conflict, "lifecycle_conflict");
        }
        using var again = await FinalizeAsync(arranged);
        await ProblemAsync(again, HttpStatusCode.Conflict, "lifecycle_conflict");
    }

    [Test]
    public async Task AnEndedContractShouldBeFinalizedOnItsOwnAndNotChargedTwice()
    {
        var arranged = await ArrangeAsync("CHG-END");
        var setup = arranged.Setup;
        await CloseEarlyAsync(arranged);

        using (
            var contract = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                $"{Period(arranged)}/contracts/{arranged.ContractId:D}/finalize",
                new { }
            )
        )
        {
            var body = await ReadAsync(contract, HttpStatusCode.OK);
            body.GetProperty("status").GetString().ShouldBe("open");
            var own = body.GetProperty("contracts")[0];
            own.GetProperty("finalized").GetBoolean().ShouldBeTrue();
            own.GetProperty("actualEndDate")
                .GetString()
                .ShouldBe($"{s_lastStart.AddDays(10):yyyy-MM-dd}");
            ChargeOf(own, "DIEN").GetProperty("quantity").GetInt64().ShouldBe(20);
            ChargeOf(own, "NET").GetProperty("chargeableDays").GetInt32().ShouldBe(10);
        }
        var before = (await FinalizedAsync(arranged)).Length;

        // Nobody lives there at the end, so the period needs no periodic reading.
        using (var period = await FinalizeAsync(arranged))
        {
            await ReadAsync(period, HttpStatusCode.OK);
        }
        (await FinalizedAsync(arranged)).Length.ShouldBe(before);
    }

    [Test]
    public async Task ACorrectionAndThePeriodFinalizationShouldNotBothCommit()
    {
        var arranged = await ArrangeAsync("CHG-RACE-READ");
        await RecordReadingAsync(arranged, 145);
        var readingId = ChargeOf(await ChargesAsync(arranged), "DIEN")
            .GetProperty("segments")[0]
            .GetProperty("toReadingId")
            .GetGuid();
        var version = await PeriodVersionAsync(arranged);
        var propertyId = arranged.Setup.Property.Id;

        var gate = new HierarchyConcurrencyTests.SaveGate();
        var outcomes = await Task.WhenAll(
                SendTogetherAsync(
                    new FinalizeBillingPeriodCommand(propertyId, arranged.PeriodId, version),
                    gate,
                    "CHG-RACE-READ-mgr@local"
                ),
                SendTogetherAsync(
                    new CorrectMeterReadingCommand(
                        propertyId,
                        readingId,
                        s_lastEnd,
                        160,
                        "Đọc nhầm số"
                    ),
                    gate,
                    "CHG-RACE-READ-mgr@local"
                )
            )
            .WaitAsync(TimeSpan.FromSeconds(30));

        outcomes.Count(kind => kind is null).ShouldBe(1);
        outcomes.Single(kind => kind is not null).ShouldBe(ApplicationErrorKind.Concurrency);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalized = await db.BillingPeriods.AnyAsync(period =>
            period.Id == arranged.PeriodId && period.Status == BillingPeriodStatus.Finalized
        );
        var official = await db
            .MeterReadings.Where(reading =>
                reading.BillingPeriodId == arranged.PeriodId
                && reading.Status == ReadingStatus.Official
            )
            .SingleAsync();
        // The one that lost leaves no trace: a finalized period keeps the reading it charged.
        (await db.FinalizedCharges.CountAsync()).ShouldBe(finalized ? 3 : 0);
        official.Value.ShouldBe(finalized ? 145 : 160);
    }

    [Test]
    public async Task AUsageAndTheContractFinalizationShouldNotBothCommit()
    {
        var arranged = await ArrangeAsync("CHG-RACE-USE");
        await CloseEarlyAsync(arranged);
        var propertyId = arranged.Setup.Property.Id;

        var gate = new HierarchyConcurrencyTests.SaveGate();
        var outcomes = await Task.WhenAll(
                SendTogetherAsync(
                    new RecordServiceUsageCommand(
                        propertyId,
                        arranged.PeriodId,
                        arranged.ContractId,
                        arranged.Laundry,
                        3
                    ),
                    gate,
                    "CHG-RACE-USE-mgr@local"
                ),
                SendTogetherAsync(
                    new FinalizeContractChargesCommand(
                        propertyId,
                        arranged.PeriodId,
                        arranged.ContractId
                    ),
                    gate,
                    "CHG-RACE-USE-mgr@local"
                )
            )
            .WaitAsync(TimeSpan.FromSeconds(30));

        outcomes.Count(kind => kind is null).ShouldBe(1);
        outcomes.Single(kind => kind is not null).ShouldBe(ApplicationErrorKind.Concurrency);
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalized = await db.ContractChargeFinalizations.AnyAsync();
        var usages = await db.ServiceUsages.CountAsync();
        // A finalized Contract never gains a usage afterwards, and a recorded usage is never skipped.
        usages.ShouldBe(finalized ? 0 : 1);
    }

    /// <summary>Sends a command whose save waits for the other command's save, so both read the same state.</summary>
    private static async Task<ApplicationErrorKind?> SendTogetherAsync<T>(
        IRequest<Result<T>> command,
        HierarchyConcurrencyTests.SaveGate gate,
        string manager
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        ((TestCurrentUser)scope.ServiceProvider.GetRequiredService<IUser>()).OverrideId = (
            await db.Users.SingleAsync(user => user.UserName == manager)
        ).Id;
        using var context = TestDbContext.Use(inner => new HierarchyConcurrencyTests.PausingContext(
            inner,
            gate
        ));
        var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(command);
        return result.IsFailure ? result.Error.Kind : null;
    }

    /// <summary>Closes the Contract ten days into the month, handing the Meter back at 120.</summary>
    private static async Task CloseEarlyAsync(Arranged arranged)
    {
        var setup = arranged.Setup;
        using var closed = await ContractFlow.SendAsync(
            setup.Manager,
            HttpMethod.Post,
            setup,
            $"/{arranged.ContractId:D}/close",
            new
            {
                actualEndDate = s_lastStart.AddDays(10),
                roomTarget = "available",
                reason = "Trả phòng sớm",
                version = await ContractFlow.CurrentVersionAsync(
                    setup.Manager,
                    setup,
                    arranged.ContractId
                ),
                readings = new[] { new { meterId = arranged.Meter, value = 120 } },
            }
        );
        closed.StatusCode.ShouldBe(HttpStatusCode.OK, await closed.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> FinalizeContractAsync(Arranged arranged) =>
        HierarchyTestSupport.SendAsync(
            arranged.Setup.Manager,
            HttpMethod.Post,
            $"{Period(arranged)}/contracts/{arranged.ContractId:D}/finalize",
            new { }
        );

    private static async Task<Guid> ServiceIdAsync(Arranged arranged, string code)
    {
        using var list = await HierarchyTestSupport.SendAsync(
            arranged.Setup.Manager,
            HttpMethod.Get,
            $"/api/v1/properties/{arranged.Setup.Property.Id:D}/services"
        );
        return (await ReadAsync(list, HttpStatusCode.OK))
            .EnumerateArray()
            .Single(service => service.GetProperty("code").GetString() == code)
            .GetProperty("id")
            .GetGuid();
    }
}
