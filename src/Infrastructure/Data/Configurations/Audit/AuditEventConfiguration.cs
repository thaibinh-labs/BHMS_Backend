using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Audit;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable(
            "AuditEvents",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_AuditEvents_OutcomeReason",
                    $"(\"Outcome\" = '{AuditOutcome.Succeeded}' AND \"ReasonCode\" IS NULL) OR "
                        + $"(\"Outcome\" = '{AuditOutcome.Denied}' AND \"ReasonCode\" IS NOT NULL)"
                );
                table.HasCheckConstraint(
                    "CK_AuditEvents_UserActor",
                    $"\"ActorKind\" <> '{AuditActorKind.User}' OR \"ActorId\" IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "CK_AuditEvents_BusinessReason_Succeeded",
                    $"\"BusinessReason\" IS NULL OR \"Outcome\" = '{AuditOutcome.Succeeded}'"
                );
                table.HasCheckConstraint(
                    "CK_AuditEvents_PropertyLifecycleSnapshot",
                    $"\"Action\" NOT IN ('{AuditAction.DeactivateProperty}', '{AuditAction.ReactivateProperty}', '{AuditAction.DeactivateBuilding}', '{AuditAction.ReactivateBuilding}', '{AuditAction.DeactivateFloor}', '{AuditAction.ReactivateFloor}', '{AuditAction.DeactivateRoom}', '{AuditAction.ReactivateRoom}') OR "
                        + $"\"Outcome\" <> '{AuditOutcome.Succeeded}' OR "
                        + "(coalesce(length(btrim(\"BusinessReason\")), 0) > 0 "
                        + "AND coalesce(length(btrim(\"ResourceReference\")), 0) > 0)"
                );
            }
        );

        builder.HasKey(auditEvent => auditEvent.Id);
        builder
            .Property(auditEvent => auditEvent.ActorKind)
            .HasMaxLength(AuditLimits.ActorKindMaxLength);
        builder.Property(auditEvent => auditEvent.ActorRolesJson).HasColumnType("jsonb");
        builder.Property(auditEvent => auditEvent.ActorCapabilitiesJson).HasColumnType("jsonb");
        builder.Property(auditEvent => auditEvent.Action).HasMaxLength(AuditLimits.ActionMaxLength);
        builder
            .Property(auditEvent => auditEvent.RequiredCapability)
            .HasMaxLength(AuditLimits.CapabilityMaxLength);
        builder
            .Property(auditEvent => auditEvent.ResourceType)
            .HasMaxLength(AuditLimits.ResourceTypeMaxLength);
        builder
            .Property(auditEvent => auditEvent.Outcome)
            .HasMaxLength(AuditLimits.OutcomeMaxLength);
        builder
            .Property(auditEvent => auditEvent.ReasonCode)
            .HasMaxLength(AuditLimits.ReasonCodeMaxLength);
        builder
            .Property(auditEvent => auditEvent.BusinessReason)
            .HasMaxLength(AuditLimits.BusinessReasonMaxLength);
        builder
            .Property(auditEvent => auditEvent.ResourceReference)
            .HasMaxLength(AuditLimits.ResourceReferenceMaxLength);
        builder.Property(auditEvent => auditEvent.ChangesJson).HasColumnType("jsonb");
        builder
            .Property(auditEvent => auditEvent.WorkflowReference)
            .HasMaxLength(AuditLimits.WorkflowReferenceMaxLength);
        builder
            .Property(auditEvent => auditEvent.TraceId)
            .HasMaxLength(AuditLimits.TraceIdMaxLength);

        builder
            .HasIndex(auditEvent => new { auditEvent.OccurredAtUtc, auditEvent.Id })
            .IsDescending(true, true)
            .IsCreatedConcurrently();
        builder
            .HasIndex(auditEvent => new
            {
                auditEvent.ActorId,
                auditEvent.OccurredAtUtc,
                auditEvent.Id,
            })
            .HasFilter("\"ActorId\" IS NOT NULL")
            .IsDescending(false, true, true)
            .IsCreatedConcurrently();
        builder
            .HasIndex(auditEvent => new
            {
                auditEvent.ResourceType,
                auditEvent.ResourceId,
                auditEvent.OccurredAtUtc,
                auditEvent.Id,
            })
            .IsDescending(false, false, true, true)
            .IsCreatedConcurrently();
        builder
            .HasIndex(auditEvent => new
            {
                auditEvent.WorkflowReference,
                auditEvent.OccurredAtUtc,
                auditEvent.Id,
            })
            .HasFilter("\"WorkflowReference\" IS NOT NULL")
            .IsDescending(false, true, true)
            .IsCreatedConcurrently();
        builder
            .HasIndex(auditEvent => new
            {
                auditEvent.PropertyId,
                auditEvent.OccurredAtUtc,
                auditEvent.Id,
            })
            .HasFilter("\"PropertyId\" IS NOT NULL")
            .IsDescending(false, true, true)
            .IsCreatedConcurrently();
        builder
            .HasIndex(auditEvent => new
            {
                auditEvent.PropertyId,
                auditEvent.ActorId,
                auditEvent.OccurredAtUtc,
                auditEvent.Id,
            })
            .HasFilter("\"PropertyId\" IS NOT NULL AND \"ActorId\" IS NOT NULL")
            .IsDescending(false, false, true, true)
            .IsCreatedConcurrently();
        builder
            .HasIndex(auditEvent => new
            {
                auditEvent.PropertyId,
                auditEvent.Action,
                auditEvent.OccurredAtUtc,
                auditEvent.Id,
            })
            .HasFilter("\"PropertyId\" IS NOT NULL")
            .IsDescending(false, false, true, true)
            .IsCreatedConcurrently();
        // Measured sparse-denial queries otherwise scan tens of thousands of success rows.
        builder
            .HasIndex(
                auditEvent => new
                {
                    auditEvent.PropertyId,
                    auditEvent.OccurredAtUtc,
                    auditEvent.Id,
                },
                "IX_AuditEvents_Denied_PropertyTime"
            )
            .HasFilter($"\"PropertyId\" IS NOT NULL AND \"Outcome\" = '{AuditOutcome.Denied}'")
            .IsDescending(false, true, true)
            .IsCreatedConcurrently();
        builder
            .HasIndex(
                auditEvent => new { auditEvent.OccurredAtUtc, auditEvent.Id },
                "IX_AuditEvents_Denied_Time"
            )
            .HasFilter($"\"Outcome\" = '{AuditOutcome.Denied}'")
            .IsDescending(true, true)
            .IsCreatedConcurrently();
    }
}
