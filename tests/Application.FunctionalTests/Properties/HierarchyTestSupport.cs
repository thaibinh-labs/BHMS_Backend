using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Billing;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Payments;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

internal static class HierarchyTestSupport
{
    public static async Task<Building> AddBuildingAsync(Property property, string code)
    {
        var building = Building.Create(property.Id, code, code);
        await TestApp.AddAsync(building);
        return building;
    }

    internal sealed class FailAfterSaveContext(
        IApplicationDbContext inner,
        Exception? failure = null,
        bool rejectReadsAfterClear = false
    ) : IApplicationDbContext
    {
        private bool _cleared;

        public void ClearTracking()
        {
            inner.ClearTracking();
            _cleared = true;
        }

        private void CheckRead()
        {
            if (_cleared && rejectReadsAfterClear)
            {
                throw new InvalidOperationException(
                    "Post-rollback resource enrichment is forbidden."
                );
            }
        }

        public DbSet<Property> Properties
        {
            get
            {
                CheckRead();
                return inner.Properties;
            }
        }
        public DbSet<Building> Buildings
        {
            get
            {
                CheckRead();
                return inner.Buildings;
            }
        }
        public DbSet<Floor> Floors
        {
            get
            {
                CheckRead();
                return inner.Floors;
            }
        }

        public DbSet<Room> Rooms
        {
            get
            {
                CheckRead();
                return inner.Rooms;
            }
        }

        public DbSet<Tenant> Tenants
        {
            get
            {
                CheckRead();
                return inner.Tenants;
            }
        }

        public DbSet<TenantPropertyLink> TenantPropertyLinks
        {
            get
            {
                CheckRead();
                return inner.TenantPropertyLinks;
            }
        }

        public DbSet<TenantAttachment> TenantAttachments
        {
            get
            {
                CheckRead();
                return inner.TenantAttachments;
            }
        }

        public void SetOriginalVersion<TEntity>(TEntity entity, uint version)
            where TEntity : class, IVersioned => inner.SetOriginalVersion(entity, version);

        public DbSet<Contract> Contracts
        {
            get
            {
                CheckRead();
                return inner.Contracts;
            }
        }

        public DbSet<ContractMember> ContractMembers
        {
            get
            {
                CheckRead();
                return inner.ContractMembers;
            }
        }

        public DbSet<ContractDeposit> ContractDeposits
        {
            get
            {
                CheckRead();
                return inner.ContractDeposits;
            }
        }

        public DbSet<ContractAttachment> ContractAttachments
        {
            get
            {
                CheckRead();
                return inner.ContractAttachments;
            }
        }

        public DbSet<Occupancy> Occupancies
        {
            get
            {
                CheckRead();
                return inner.Occupancies;
            }
        }

        public DbSet<Meter> Meters
        {
            get
            {
                CheckRead();
                return inner.Meters;
            }
        }

        public DbSet<MeterReading> MeterReadings
        {
            get
            {
                CheckRead();
                return inner.MeterReadings;
            }
        }

        public DbSet<BillingPeriod> BillingPeriods
        {
            get
            {
                CheckRead();
                return inner.BillingPeriods;
            }
        }

        public DbSet<ServiceDefinition> Services
        {
            get
            {
                CheckRead();
                return inner.Services;
            }
        }

        public DbSet<ServicePolicySeries> PolicySeries
        {
            get
            {
                CheckRead();
                return inner.PolicySeries;
            }
        }

        public DbSet<ServicePolicyVersion> PolicyVersions
        {
            get
            {
                CheckRead();
                return inner.PolicyVersions;
            }
        }

        public DbSet<ServiceUsage> ServiceUsages
        {
            get
            {
                CheckRead();
                return inner.ServiceUsages;
            }
        }

        public DbSet<FinalizedCharge> FinalizedCharges
        {
            get
            {
                CheckRead();
                return inner.FinalizedCharges;
            }
        }

        public DbSet<ContractChargeFinalization> ContractChargeFinalizations
        {
            get
            {
                CheckRead();
                return inner.ContractChargeFinalizations;
            }
        }

        public DbSet<Invoice> Invoices
        {
            get
            {
                CheckRead();
                return inner.Invoices;
            }
        }

        public DbSet<InvoiceLine> InvoiceLines
        {
            get
            {
                CheckRead();
                return inner.InvoiceLines;
            }
        }

        public DbSet<Payment> Payments
        {
            get
            {
                CheckRead();
                return inner.Payments;
            }
        }

        public DbSet<PaymentAllocation> PaymentAllocations
        {
            get
            {
                CheckRead();
                return inner.PaymentAllocations;
            }
        }

        public DbSet<PaymentRefund> PaymentRefunds
        {
            get
            {
                CheckRead();
                return inner.PaymentRefunds;
            }
        }

        public DbSet<InvoiceAdjustment> InvoiceAdjustments
        {
            get
            {
                CheckRead();
                return inner.InvoiceAdjustments;
            }
        }

        public DbSet<ContractServiceAssignment> ContractServiceAssignments
        {
            get
            {
                CheckRead();
                return inner.ContractServiceAssignments;
            }
        }

        public Task<IApplicationTransaction> BeginSerializableTransactionAsync(
            CancellationToken cancellationToken = default
        ) => inner.BeginSerializableTransactionAsync(cancellationToken);

        public Task<IApplicationTransaction> BeginReadSnapshotAsync(
            CancellationToken cancellationToken = default
        ) => inner.BeginReadSnapshotAsync(cancellationToken);

        public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            await inner.SaveChangesAsync(cancellationToken);
            // Exercise rollback after the business record and success audit reached PostgreSQL.
            throw failure
                ?? new InvalidOperationException(
                    "Injected failure after SaveChanges and before commit."
                );
        }
    }

    public static async Task<Property> AddPropertyAsync(string code)
    {
        var property = Property.Create(code, code);
        await TestApp.AddAsync(property);
        return property;
    }

    public static async Task<string> TokenAsync(Guid userId)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var user = await services
            .GetRequiredService<UserManager<ApplicationUser>>()
            .FindByIdAsync(userId.ToString("D"));
        user.ShouldNotBeNull();
        var principal = await services
            .GetRequiredService<SignInManager<ApplicationUser>>()
            .CreateUserPrincipalAsync(user);
        var options = services
            .GetRequiredService<IOptionsMonitor<BearerTokenOptions>>()
            .Get(IdentityConstants.BearerScheme);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        return options.BearerTokenProtector.Protect(
            new AuthenticationTicket(
                principal,
                new AuthenticationProperties
                {
                    IssuedUtc = now,
                    ExpiresUtc = now.Add(options.BearerTokenExpiration),
                },
                IdentityConstants.BearerScheme
            )
        );
    }

    public static async Task AssignAsync(
        Guid ownerId,
        Guid userId,
        Property property,
        string roleName
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var role = await services
            .GetRequiredService<RoleManager<ApplicationRole>>()
            .FindByNameAsync(roleName);
        role.ShouldNotBeNull();
        var access = services.GetRequiredService<IAccessReader>();
        (
            await access.SetUserAccessAsync(
                ownerId,
                userId,
                await access.GetAccessVersionAsync(userId),
                false,
                [new PropertyAccessAssignment(property.Id, role.Name!)]
            )
        ).ShouldSucceed();
    }

    public static async Task<HttpResponseMessage> SendAsync(
        string token,
        HttpMethod method,
        string path,
        object? body = null
    )
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        return await FunctionalTestSetup.Client.SendAsync(request);
    }

    public static async Task<T> ReadAsync<T>(
        HttpResponseMessage response,
        HttpStatusCode expected = HttpStatusCode.OK
    )
        where T : class
    {
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync());
        var result = await response.Content.ReadFromJsonAsync<T>();
        result.ShouldNotBeNull();
        return result;
    }
}
