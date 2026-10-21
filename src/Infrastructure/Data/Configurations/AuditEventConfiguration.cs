using BHMS_Backend.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations;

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
                    "(\"Outcome\" = 'Succeeded' AND \"ReasonCode\" IS NULL) OR "
                        + "(\"Outcome\" = 'Denied' AND \"ReasonCode\" IS NOT NULL)"
                );
                table.HasCheckConstraint(
                    "CK_AuditEvents_UserActor",
                    "\"ActorKind\" <> 'User' OR \"ActorId\" IS NOT NULL"
                );
                table.HasCheckConstraint(
                    "CK_AuditEvents_BusinessReason_Succeeded",
                    "\"BusinessReason\" IS NULL OR \"Outcome\" = 'Succeeded'"
                );
                table.HasCheckConstraint(
                    "CK_AuditEvents_PropertyLifecycleSnapshot",
                    "\"Action\" NOT IN ('property.deactivate', 'property.reactivate', 'building.deactivate', 'building.reactivate', 'floor.deactivate', 'floor.reactivate', 'room.deactivate', 'room.reactivate') OR "
                        + "\"Outcome\" <> 'Succeeded' OR "
                        + "(coalesce(length(btrim(\"BusinessReason\")), 0) > 0 "
                        + "AND coalesce(length(btrim(\"ResourceReference\")), 0) > 0)"
                );
            }
        );

        builder.HasKey(auditEvent => auditEvent.Id);
        builder.Property(auditEvent => auditEvent.ActorKind).HasMaxLength(32);
        builder.Property(auditEvent => auditEvent.ActorRolesJson).HasColumnType("jsonb");
        builder.Property(auditEvent => auditEvent.ActorCapabilitiesJson).HasColumnType("jsonb");
        builder.Property(auditEvent => auditEvent.Action).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.RequiredCapability).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.ResourceType).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.Outcome).HasMaxLength(32);
        builder.Property(auditEvent => auditEvent.ReasonCode).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.BusinessReason).HasMaxLength(500);
        builder.Property(auditEvent => auditEvent.ResourceReference).HasMaxLength(256);
        builder.Property(auditEvent => auditEvent.ChangesJson).HasColumnType("jsonb");
        builder.Property(auditEvent => auditEvent.WorkflowReference).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.TraceId).HasMaxLength(32);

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
            .HasFilter("\"PropertyId\" IS NOT NULL AND \"Outcome\" = 'Denied'")
            .IsDescending(false, true, true)
            .IsCreatedConcurrently();
        builder
            .HasIndex(
                auditEvent => new { auditEvent.OccurredAtUtc, auditEvent.Id },
                "IX_AuditEvents_Denied_Time"
            )
            .HasFilter("\"Outcome\" = 'Denied'")
            .IsDescending(true, true)
            .IsCreatedConcurrently();
    }
}
