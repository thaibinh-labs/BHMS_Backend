using System.Reflection;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Auditing.Mapping;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Infrastructure.Identity.Mapping;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Mapping;

public sealed class InfrastructureMappingTests
{
    private const string UserId = "00000000-0000-0000-0000-000000000123";
    private IMapper _mapper = null!;

    [OneTimeSetUp]
    public void SetUpMapper()
    {
        var configuration = new MapperConfiguration(
            options =>
            {
                options.ShouldUseConstructor = constructor => constructor.IsPublic;
                options.AddMaps(typeof(IdentityMappingProfile).Assembly);
            },
            NullLoggerFactory.Instance
        );
        configuration.AssertConfigurationIsValid();
        _mapper = configuration.CreateMapper();
    }

    [TestCase(typeof(IdentityMappingProfile))]
    [TestCase(typeof(AuditReadMappingProfile))]
    public void ProfilesShouldValidateIndependently(Type profileType)
    {
        var configuration = new MapperConfiguration(
            options =>
            {
                options.ShouldUseConstructor = constructor => constructor.IsPublic;
                options.AddProfile(profileType);
            },
            NullLoggerFactory.Instance
        );

        Should.NotThrow(configuration.AssertConfigurationIsValid);
    }

    [TestCase("login", "email", "display", "login", "display")]
    [TestCase("login", "email", null, "login", "login")]
    [TestCase(null, "email", null, "email", "email")]
    [TestCase(null, null, null, UserId, UserId)]
    [TestCase("", "email", null, "", "")]
    [TestCase(null, "", null, "", "")]
    [TestCase("login", "email", "", "login", "")]
    public void AccountMappingShouldPreserveNullAndEmptyFallbacks(
        string? login,
        string? email,
        string? displayName,
        string expectedLogin,
        string expectedDisplayName
    )
    {
        var user = new ApplicationUser
        {
            Id = Guid.Parse(UserId),
            UserName = login,
            Email = email,
            DisplayName = displayName,
        };

        var snapshot = _mapper.Map<UserAccountSnapshot>(user);

        snapshot.LoginIdentifier.ShouldBe(expectedLogin);
        snapshot.DisplayName.ShouldBe(expectedDisplayName);
        new[] { user }
            .AsQueryable()
            .ProjectTo<UserAccountSnapshot>(_mapper.ConfigurationProvider)
            .Single()
            .ShouldBe(snapshot);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AccountMappingShouldPreserveRevisionStatusAndNullableMetadata(bool hasMetadata)
    {
        DateTimeOffset? createdAt = hasMetadata
            ? new DateTimeOffset(2026, 10, 16, 1, 0, 0, TimeSpan.Zero)
            : null;
        DateTimeOffset? modifiedAt = createdAt?.AddHours(1);
        Guid? createdBy = hasMetadata ? Guid.NewGuid() : null;
        Guid? modifiedBy = hasMetadata ? Guid.NewGuid() : null;
        var user = new ApplicationUser
        {
            Id = Guid.Parse(UserId),
            UserName = "login",
            DisplayName = "Display",
            IsActive = false,
            CreatedAtUtc = createdAt,
            CreatedByUserId = createdBy,
            LastModifiedAtUtc = modifiedAt,
            LastModifiedByUserId = modifiedBy,
        };

        _mapper
            .Map<UserAccountSnapshot>(user)
            .ShouldBe(
                new UserAccountSnapshot(
                    user.Id,
                    "login",
                    "Display",
                    false,
                    user.AccessVersion,
                    createdAt,
                    createdBy,
                    modifiedAt,
                    modifiedBy
                )
            );
    }

    [TestCase(null, "")]
    [TestCase("", "")]
    [TestCase("Display", "Display")]
    public void AuditActorShouldUseOnlyDisplayNameAndPreserveInactiveStatus(
        string? displayName,
        string expectedName
    )
    {
        var user = new ApplicationUser
        {
            Id = Guid.Parse(UserId),
            UserName = "must-not-be-a-display-fallback",
            DisplayName = displayName,
            IsActive = false,
        };

        var actor = _mapper.Map<AuditActorDto>(user);

        actor.ShouldBe(new AuditActorDto(user.Id, expectedName, false));
        new[] { user }
            .AsQueryable()
            .ProjectTo<AuditActorDto>(_mapper.ConfigurationProvider)
            .Single()
            .ShouldBe(actor);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AuditSummaryShouldPreserveMetadataWithoutInterpretingStoredDetail(
        bool hasOptionalValues
    )
    {
        var id = Guid.NewGuid();
        var occurredAt = new DateTimeOffset(2026, 10, 16, 2, 0, 0, TimeSpan.Zero);
        Guid? actorId = hasOptionalValues ? Guid.NewGuid() : null;
        Guid? resourceId = hasOptionalValues ? Guid.NewGuid() : null;
        Guid? propertyId = hasOptionalValues ? Guid.NewGuid() : null;
        var reason = hasOptionalValues ? "reason" : null;
        var reference = hasOptionalValues ? "P-REF" : null;
        var workflow = hasOptionalValues ? "workflow" : null;
        var stored = (AuditEvent)
            Activator.CreateInstance(
                typeof(AuditEvent),
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new object?[]
                {
                    id,
                    occurredAt,
                    "User",
                    actorId,
                    "unparsed-role-json",
                    "unparsed-capability-json",
                    "property.update",
                    "property.manage",
                    "Property",
                    resourceId,
                    propertyId,
                    "Succeeded",
                    reason,
                    "private-reason",
                    reference,
                    "unparsed-changes-json",
                    workflow,
                    "trace",
                },
                null
            )!;

        var summary = _mapper.Map<AuditSummaryDto>(stored);

        summary.ShouldBe(
            new AuditSummaryDto(
                id,
                occurredAt,
                "User",
                actorId,
                "property.update",
                "Property",
                resourceId,
                propertyId,
                reference,
                "Succeeded",
                reason,
                workflow
            )
        );
        new[] { stored }
            .AsQueryable()
            .ProjectTo<AuditSummaryDto>(_mapper.ConfigurationProvider)
            .Single()
            .ShouldBe(summary);
    }
}
