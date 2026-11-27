using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Commands.ActivateContract;
using BHMS_Backend.Application.Contracts.Commands.AddContractAttachment;
using BHMS_Backend.Application.Contracts.Commands.CancelContract;
using BHMS_Backend.Application.Contracts.Commands.CloseContract;
using BHMS_Backend.Application.Contracts.Commands.ConfirmMoveIn;
using BHMS_Backend.Application.Contracts.Commands.CreateContract;
using BHMS_Backend.Application.Contracts.Commands.RecordDeposit;
using BHMS_Backend.Application.Contracts.Commands.RemoveContractAttachment;
using BHMS_Backend.Application.Contracts.Commands.ReviseContract;
using BHMS_Backend.Application.Contracts.Commands.SaveContractParticipants;
using BHMS_Backend.Application.Contracts.Commands.SubmitContract;
using BHMS_Backend.Application.Contracts.Commands.UpdateContract;
using BHMS_Backend.Application.Contracts.Commands.VoidDeposit;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Commands.UpdateProperty;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;
using BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;
using BHMS_Backend.Application.Properties.Rooms.Commands.SetRoomStatus;
using BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;
using BHMS_Backend.Application.Tenants.Commands.CreateTenant;
using BHMS_Backend.Application.Tenants.Commands.DeactivateTenant;
using BHMS_Backend.Application.Tenants.Commands.EndTenantLink;
using BHMS_Backend.Application.Tenants.Commands.LinkTenant;
using BHMS_Backend.Application.Tenants.Commands.ReactivateTenant;
using BHMS_Backend.Application.Tenants.Commands.RemoveTenantAttachment;
using BHMS_Backend.Application.Tenants.Commands.SetTenantAttachment;
using BHMS_Backend.Application.Tenants.Commands.UpdateTenant;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Application.FunctionalTests.Audit;

/// <summary>
/// Pins every stored audit event, success and denial, that the live operations write today.
/// The approved file is the contract; a changed event shows up as a diff against it.
/// </summary>
public sealed partial class AuditParityTests : TestBase
{
    private const string Password = "ParityTesting1234!";
    private const string NewPassword = "ParityChanged1234!";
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

    private readonly Dictionary<Guid, string> _names = [];
    private readonly List<IBaseRequest> _sent = [];
    private readonly List<IApplicationResult> _results = [];

    [Test]
    public async Task LiveOperationsShouldStoreTheApprovedEvents()
    {
        var owner = Name(await TestApp.RunAsOwnerAsync(), "owner");
        var outsider = Name(
            await TestApp.RunAsUserAsync("parity-outsider@local", Password, []),
            "outsider"
        );

        var property = Name(
            (await SendAsync(owner, new CreatePropertyCommand("PAR-P", "Parity", null, null))).Id,
            "property"
        );
        await SendAsync(
            owner,
            new UpdatePropertyCommand(
                property,
                "Parity renamed",
                "Private address",
                null,
                await VersionAsync<Domain.Properties.Property>(property)
            )
        );
        var building = Name(
            (await SendAsync(owner, new CreateBuildingCommand(property, "PAR-B", "Block"))).Id,
            "building"
        );
        await SendAsync(
            owner,
            new UpdateBuildingCommand(
                property,
                building,
                "Block renamed",
                await VersionAsync<Domain.Properties.Building>(building)
            )
        );
        var floor = Name(
            (
                await SendAsync(
                    owner,
                    new CreateFloorCommand(property, building, "PAR-F", "Ground", 1)
                )
            ).Id,
            "floor"
        );
        await SendAsync(
            owner,
            new UpdateFloorCommand(
                property,
                building,
                floor,
                "Ground renamed",
                2,
                await VersionAsync<Domain.Properties.Floor>(floor)
            )
        );
        var room = Name(
            (
                await SendAsync(
                    owner,
                    new CreateRoomCommand(
                        property,
                        building,
                        floor,
                        "PAR-R1",
                        "Studio",
                        20.5m,
                        3_000_000,
                        2,
                        "available"
                    )
                )
            ).Id,
            "room"
        );
        await SendAsync(
            owner,
            new UpdateRoomCommand(
                property,
                room,
                "Suite",
                25m,
                3_500_000,
                2,
                building,
                floor,
                await VersionAsync<Domain.Properties.Room>(room)
            )
        );
        await DenyAsync(
            owner,
            new SetFloorStatusCommand(
                property,
                building,
                floor,
                false,
                "Close floor",
                await VersionAsync<Domain.Properties.Floor>(floor)
            )
        );
        await SetHierarchyStatusAsync(owner, property, building, floor, room, false);
        await SetHierarchyStatusAsync(owner, property, building, floor, room, true);

        var other = Name(
            (await SendAsync(owner, new CreatePropertyCommand("PAR-P2", "Other", null, null))).Id,
            "other-property"
        );
        var staff = await UsersAsync(owner, outsider, property);

        var holder = Name(
            (
                await SendAsync(
                    owner,
                    new CreateTenantCommand(
                        property,
                        "Nguyễn Văn An",
                        "0901 234 567",
                        IdentityDocument: new("CCCD", "079099000123", null, null)
                    )
                )
            ).Id,
            "holder"
        );
        var roommate = Name(
            (
                await SendAsync(
                    owner,
                    new CreateTenantCommand(property, "Trần Thị Bình", "0900 111 222")
                )
            ).Id,
            "roommate"
        );
        var spare = Name(
            (await SendAsync(owner, new CreateTenantCommand(property, "Lê Văn Cường"))).Id,
            "spare"
        );
        await TenantsAsync(owner, property, other, holder, spare);
        await ContractsAsync(owner, property, room, holder, roommate);

        foreach (
            var request in _sent
                .Where(request => request.GetType().GetCustomAttributes<AuthorizeAttribute>().Any())
                .ToArray()
        )
        {
            await DenyAsync(outsider, request);
        }
        await DenyAsync(
            staff,
            new UpdatePropertyCommand(
                property,
                "Denied",
                null,
                null,
                await VersionAsync<Domain.Properties.Property>(property)
            )
        );

        await VerifyAsync(await RenderAsync());
    }

    [Test]
    public async Task BootstrapOwnerShouldStoreTheApprovedSystemEvent()
    {
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var services = scope.ServiceProvider;
            await new ApplicationDbContextInitialiser(
                NullLogger<ApplicationDbContextInitialiser>.Instance,
                services.GetRequiredService<ApplicationDbContext>(),
                services.GetRequiredService<RoleManager<ApplicationRole>>(),
                services.GetRequiredService<UserManager<ApplicationUser>>(),
                Options.Create(
                    new BootstrapOwnerOptions
                    {
                        Enabled = true,
                        Email = "parity-bootstrap@local",
                        Password = Password,
                    }
                ),
                services.GetRequiredService<AuditRecorder>()
            ).TrySeedAsync();
        }
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users;
            Name(
                (await users.SingleAsync(user => user.Email == "parity-bootstrap@local")).Id,
                "bootstrap-owner"
            );
        }

        await VerifyAsync(await RenderAsync());
    }

    private async Task SetHierarchyStatusAsync(
        Guid owner,
        Guid property,
        Guid building,
        Guid floor,
        Guid room,
        bool reactivate
    )
    {
        var reason = reactivate ? "Reopen" : "Close";
        IBaseRequest[] steps =
        [
            new SetRoomStatusCommand(property, room, reactivate, reason, 0),
            new SetFloorStatusCommand(property, building, floor, reactivate, reason, 0),
            new SetBuildingStatusCommand(property, building, reactivate, reason, 0),
            new SetPropertyStatusCommand(property, reactivate, reason, 0),
        ];
        foreach (var step in reactivate ? steps.Reverse() : steps)
        {
            IBaseRequest current = step switch
            {
                SetRoomStatusCommand value => value with
                {
                    Version = await VersionAsync<Domain.Properties.Room>(room),
                },
                SetFloorStatusCommand value => value with
                {
                    Version = await VersionAsync<Domain.Properties.Floor>(floor),
                },
                SetBuildingStatusCommand value => value with
                {
                    Version = await VersionAsync<Domain.Properties.Building>(building),
                },
                SetPropertyStatusCommand value => value with
                {
                    Version = await VersionAsync<Domain.Properties.Property>(property),
                },
                _ => throw new InvalidOperationException(),
            };
            await SendAsync(owner, current);
        }
    }

    private async Task<Guid> UsersAsync(Guid owner, Guid outsider, Guid property)
    {
        var staff = Name(
            (
                await SendAsync(
                    owner,
                    new CreateUserAccountCommand(
                        new UserProfile("parity-staff@local", "Parity Staff"),
                        new InitialCredentials(Password),
                        new InitialUserAccess(false, [new(property, Roles.Manager)]),
                        "Hire"
                    )
                )
            ).Id,
            "staff"
        );
        await SendAsync(
            owner,
            new UpdateUserAccountCommand(
                staff,
                await AccessVersionAsync(staff),
                "Staff renamed",
                "Rename"
            )
        );
        await SendAsync(
            owner,
            new ResetUserPasswordCommand(staff, await AccessVersionAsync(staff), Password, "Forgot")
        );
        await SendAsync(
            owner,
            new SetUserAccountStatusCommand(staff, await AccessVersionAsync(staff), false, "Leave")
        );
        await SendAsync(
            owner,
            new SetUserAccountStatusCommand(staff, await AccessVersionAsync(staff), true, "Return")
        );
        await SendAsync(
            owner,
            new ReplaceUserAccessCommand(
                staff,
                await AccessVersionAsync(staff),
                false,
                [new(property, Roles.CashierAccountant)]
            )
        );
        await DenyAsync(
            owner,
            new ReplaceUserAccessCommand(owner, await AccessVersionAsync(owner), false, [])
        );
        await DenyAsync(
            staff,
            new ChangeOwnPasswordCommand(
                await AccessVersionAsync(staff),
                "Wrong1234!Wrong",
                NewPassword
            )
        );
        await SendAsync(
            staff,
            new ChangeOwnPasswordCommand(await AccessVersionAsync(staff), Password, NewPassword)
        );
        return staff;
    }

    private async Task TenantsAsync(Guid owner, Guid property, Guid other, Guid holder, Guid spare)
    {
        await SendAsync(
            owner,
            new UpdateTenantCommand(
                property,
                holder,
                "Nguyễn Văn An",
                "0901 999 888",
                "an@example.com",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                new("CCCD", "079099000456", null, null),
                await VersionAsync<Domain.Tenants.Tenant>(holder),
                "Corrected document"
            )
        );
        await SendAsync(
            owner,
            new SetTenantAttachmentCommand(
                property,
                holder,
                "front",
                await VersionAsync<Domain.Tenants.Tenant>(holder),
                new MemoryStream(s_png),
                s_png.Length
            )
        );
        await SendAsync(
            owner,
            new RemoveTenantAttachmentCommand(
                property,
                holder,
                "front",
                await VersionAsync<Domain.Tenants.Tenant>(holder)
            )
        );
        await SendAsync(
            owner,
            new LinkTenantCommand(other, holder, await VersionAsync<Domain.Tenants.Tenant>(holder))
        );
        await SendAsync(
            owner,
            new EndTenantLinkCommand(
                other,
                holder,
                await VersionAsync<Domain.Tenants.Tenant>(holder),
                "  Moved out  "
            )
        );
        await SendAsync(
            owner,
            new DeactivateTenantCommand(
                property,
                spare,
                "Left",
                await VersionAsync<Domain.Tenants.Tenant>(spare)
            )
        );
        await SendAsync(
            owner,
            new ReactivateTenantCommand(
                property,
                spare,
                "Back",
                await VersionAsync<Domain.Tenants.Tenant>(spare)
            )
        );
    }

    private async Task ContractsAsync(
        Guid owner,
        Guid property,
        Guid room,
        Guid holder,
        Guid roommate
    )
    {
        var start = ContractFlow.Start;
        var contract = Name(
            (
                await SendAsync(
                    owner,
                    new CreateContractCommand(
                        property,
                        room,
                        start,
                        holder,
                        BillingDay: 5,
                        ChargeStartBasis: "contract_start",
                        AgreedDepositAmount: ContractFlow.Agreed
                    )
                )
            ).Id,
            "contract"
        );
        await SendAsync(
            owner,
            new UpdateContractCommand(
                property,
                contract,
                room,
                start,
                null,
                3_500_000,
                5,
                "contract_start",
                ContractFlow.Agreed,
                "Terms",
                "Note",
                await VersionAsync<Domain.Contracts.Contract>(contract)
            )
        );
        await DenyAsync(
            owner,
            new UpdateContractCommand(
                property,
                contract,
                room,
                start,
                null,
                3_600_000,
                5,
                "contract_start",
                ContractFlow.Agreed,
                null,
                null,
                await VersionAsync<Domain.Contracts.Contract>(contract) + 7
            )
        );
        await SendAsync(
            owner,
            new SaveContractParticipantsCommand(
                property,
                contract,
                holder,
                [],
                [new(holder, null), new(roommate, null)],
                await VersionAsync<Domain.Contracts.Contract>(contract)
            )
        );
        Name(
            (
                await SendAsync(
                    owner,
                    new RecordDepositCommand(
                        property,
                        contract,
                        ContractFlow.Agreed,
                        ContractFlow.Today,
                        "cash",
                        null
                    )
                )
            ).Id,
            "deposit"
        );
        var attachment = Name(
            (
                await SendAsync(
                    owner,
                    new AddContractAttachmentCommand(
                        property,
                        contract,
                        new MemoryStream(s_pdf),
                        s_pdf.Length
                    )
                )
            ).Id,
            "contract-attachment"
        );
        await SendAsync(owner, new RemoveContractAttachmentCommand(property, contract, attachment));
        await SendAsync(
            owner,
            new SubmitContractCommand(
                property,
                contract,
                await VersionAsync<Domain.Contracts.Contract>(contract)
            )
        );
        await SendAsync(
            owner,
            new ReviseContractCommand(
                property,
                contract,
                await VersionAsync<Domain.Contracts.Contract>(contract)
            )
        );
        await SendAsync(
            owner,
            new SubmitContractCommand(
                property,
                contract,
                await VersionAsync<Domain.Contracts.Contract>(contract)
            )
        );
        await SendAsync(
            owner,
            new ActivateContractCommand(
                property,
                contract,
                start,
                null,
                await VersionAsync<Domain.Contracts.Contract>(contract)
            )
        );
        await SendAsync(
            owner,
            new ConfirmMoveInCommand(
                property,
                contract,
                start,
                await VersionAsync<Domain.Contracts.Contract>(contract)
            )
        );
        await SendAsync(
            owner,
            new CloseContractCommand(
                property,
                contract,
                ContractFlow.Today,
                "available",
                "Lease ended",
                await VersionAsync<Domain.Contracts.Contract>(contract)
            )
        );

        var cancelled = Name(
            (
                await SendAsync(
                    owner,
                    new CreateContractCommand(
                        property,
                        room,
                        ContractFlow.Today.AddDays(1),
                        roommate,
                        AgreedDepositAmount: ContractFlow.Agreed
                    )
                )
            ).Id,
            "cancelled-contract"
        );
        var voided = Name(
            (
                await SendAsync(
                    owner,
                    new RecordDepositCommand(
                        property,
                        cancelled,
                        ContractFlow.Agreed,
                        ContractFlow.Today,
                        "bank_transfer",
                        "REF-1"
                    )
                )
            ).Id,
            "voided-deposit"
        );
        await SendAsync(owner, new VoidDepositCommand(property, cancelled, voided, "Duplicate"));
        await SendAsync(
            owner,
            new CancelContractCommand(
                property,
                cancelled,
                "Withdrawn",
                await VersionAsync<Domain.Contracts.Contract>(cancelled)
            )
        );
        await DenyAsync(
            owner,
            new CreateContractCommand(property, Guid.CreateVersion7(), start, holder)
        );
    }

    private Guid Name(Guid id, string name)
    {
        _names.TryAdd(id, name);
        return id;
    }

    private async Task<T> SendAsync<T>(Guid actor, IRequest<Result<T>> request)
    {
        await SendAsync(actor, (IBaseRequest)request);
        return ((Result<T>)_results[^1]).Value;
    }

    private async Task SendAsync(Guid actor, IBaseRequest request)
    {
        var result = (IApplicationResult)(await RawAsync(actor, request))!;
        result.IsSuccess.ShouldBeTrue(
            result.IsSuccess
                ? null
                : $"{request.GetType().Name}: {result.Error.Kind} {result.Error.SafeMessage} "
                    + string.Join(
                        "; ",
                        result.Error.FieldErrors.Select(e => $"{e.Key}={string.Join(",", e.Value)}")
                    )
        );
        _sent.Add(request);
        _results.Add(result);
    }

    private static async Task DenyAsync(Guid actor, IBaseRequest request)
    {
        var result = (IApplicationResult)(await RawAsync(actor, request))!;
        result.IsSuccess.ShouldBeFalse(request.GetType().Name);
    }

    private static async Task<object?> RawAsync(Guid actor, object request)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        ((TestCurrentUser)services.GetRequiredService<IUser>()).OverrideId = actor;
        return await services.GetRequiredService<ISender>().Send(request);
    }

    private static async Task<uint> VersionAsync<TEntity>(Guid id)
        where TEntity : class, IVersioned
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<TEntity>()
            .AsNoTracking()
            .Where(entity => EF.Property<Guid>(entity, "Id") == id)
            .Select(entity => entity.Version)
            .SingleAsync();
    }

    private static async Task<Guid> AccessVersionAsync(Guid user)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<IAccessReader>()
            .GetAccessVersionAsync(user);
    }

    private async Task<string> RenderAsync()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var events = await scope
            .ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .AuditEvents.AsNoTracking()
            .OrderBy(value => value.OccurredAtUtc)
            .ThenBy(value => value.Id)
            .ToListAsync();
        var text = new StringBuilder();
        foreach (var value in events)
        {
            text.Append(Line(value));
        }
        var unknown = new Dictionary<string, string>();
        return GuidPattern()
            .Replace(
                text.ToString(),
                match =>
                    Guid.TryParse(match.Value, out var id) && _names.TryGetValue(id, out var name)
                        ? $"<{name}>"
                    : unknown.TryGetValue(match.Value, out var known) ? known
                    : unknown[match.Value] = $"<unnamed-{unknown.Count + 1}>"
            );
    }

    private static string Line(AuditEvent value) =>
        $"""
            {value.Outcome} {value.Action}
              actor: {value.ActorKind} {value.ActorId} roles={value.ActorRolesJson}
              capabilities: {value.ActorCapabilitiesJson}
              resource: {value.ResourceType} {value.ResourceId} property={value.PropertyId}
              capability: {value.RequiredCapability} reasonCode={value.ReasonCode}
              reason: {value.BusinessReason} reference={value.ResourceReference} workflow={value.WorkflowReference}
              changes: {value.ChangesJson}

            """;

    private static async Task VerifyAsync(string received, [CallerMemberName] string test = "")
    {
        var approved = Path.Combine(SourceDirectory(), $"AuditParityTests.{test}.approved.txt");
        var expected = File.Exists(approved)
            ? (await File.ReadAllTextAsync(approved)).ReplaceLineEndings("\n")
            : null;
        received = received.ReplaceLineEndings("\n");
        if (expected != received)
        {
            await File.WriteAllTextAsync(
                approved.Replace(".approved.txt", ".received.txt", StringComparison.Ordinal),
                received
            );
        }
        received.ShouldBe(expected, $"Compare with {approved}.");
    }

    private static string SourceDirectory([CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();
}
