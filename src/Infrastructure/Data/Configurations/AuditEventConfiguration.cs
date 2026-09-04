using BHMS_Backend.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("AuditEvents", table =>
        {
            table.HasCheckConstraint(
                "CK_AuditEvents_OutcomeReason",
                "(\"Outcome\" = 'Succeeded' AND \"ReasonCode\" IS NULL) OR " +
                "(\"Outcome\" = 'Denied' AND \"ReasonCode\" IS NOT NULL)");
            table.HasCheckConstraint(
                "CK_AuditEvents_UserActor",
                "\"ActorKind\" <> 'User' OR \"ActorId\" IS NOT NULL");
        });

        builder.HasKey(auditEvent => auditEvent.Id);
        builder.Property(auditEvent => auditEvent.ActorKind).HasMaxLength(32);
        builder.Property(auditEvent => auditEvent.ActorId).HasMaxLength(450);
        builder.Property(auditEvent => auditEvent.ActorRolesJson).HasColumnType("jsonb");
        builder.Property(auditEvent => auditEvent.ActorCapabilitiesJson).HasColumnType("jsonb");
        builder.Property(auditEvent => auditEvent.Action).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.RequiredCapability).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.ResourceType).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.ResourceId).HasMaxLength(450);
        builder.Property(auditEvent => auditEvent.PropertyId).HasMaxLength(450);
        builder.Property(auditEvent => auditEvent.Outcome).HasMaxLength(32);
        builder.Property(auditEvent => auditEvent.ReasonCode).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.ChangesJson).HasColumnType("jsonb");
        builder.Property(auditEvent => auditEvent.WorkflowReference).HasMaxLength(128);
        builder.Property(auditEvent => auditEvent.TraceId).HasMaxLength(32);

        builder.HasIndex(auditEvent => auditEvent.OccurredAtUtc);
        builder.HasIndex(auditEvent => new { auditEvent.ActorId, auditEvent.OccurredAtUtc });
        builder.HasIndex(auditEvent => new
        {
            auditEvent.ResourceType,
            auditEvent.ResourceId,
            auditEvent.OccurredAtUtc,
        });
        builder.HasIndex(auditEvent => auditEvent.WorkflowReference)
            .HasFilter("\"WorkflowReference\" IS NOT NULL");
        builder.HasIndex(auditEvent => new { auditEvent.PropertyId, auditEvent.OccurredAtUtc })
            .HasFilter("\"PropertyId\" IS NOT NULL");
    }
}
