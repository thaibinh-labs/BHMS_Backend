using BHMS_Backend.Application.Tenants;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Tenants;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    private const int CodeLength = 16;

    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable(
            "Tenants",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_Tenants_Status",
                    $"\"Status\" IN ('{StatusValues.Active}', '{StatusValues.Inactive}')"
                );
                table.HasCheckConstraint(
                    "CK_Tenants_FullName_NotBlank",
                    "length(btrim(\"FullName\")) > 0"
                );
                table.HasCheckConstraint(
                    "CK_Tenants_Gender",
                    $"\"Gender\" IS NULL OR \"Gender\" IN ({Quoted(TenantGender.All)})"
                );
                table.HasCheckConstraint(
                    "CK_Tenants_IdentityDocument",
                    $"""
                    ("IdentityDocumentType" IS NULL AND "IdentityDocumentNumber" IS NULL
                        AND "IdentityDocumentNormalizedNumber" IS NULL AND "IdentityDocumentIssueDate" IS NULL
                        AND "IdentityDocumentIssuePlace" IS NULL)
                    OR ("IdentityDocumentType" IS NOT NULL AND "IdentityDocumentNumber" IS NOT NULL
                        AND "IdentityDocumentType" IN ({Quoted(IdentityDocumentType.All)})
                        AND length(btrim("IdentityDocumentNumber")) > 0
                        AND "IdentityDocumentNormalizedNumber" IS NOT NULL)
                    """
                );
                table.HasCheckConstraint(
                    "CK_Tenants_EmergencyContact",
                    """
                    ("EmergencyContactName" IS NULL AND "EmergencyContactRelationship" IS NULL
                        AND "EmergencyContactPhone" IS NULL AND "EmergencyContactEmail" IS NULL)
                    OR ("EmergencyContactName" IS NOT NULL AND length(btrim("EmergencyContactName")) > 0
                        AND ("EmergencyContactPhone" IS NOT NULL OR "EmergencyContactEmail" IS NOT NULL))
                    """
                );
            }
        );
        builder.HasKey(tenant => tenant.Id);
        builder.Property(tenant => tenant.FullName).HasMaxLength(Tenant.FullNameMaxLength);
        // Accent stripping can lengthen some scripts, so the search key has no fixed limit.
        builder.Property(tenant => tenant.NormalizedFullName).IsRequired();
        builder.Property(tenant => tenant.Phone).HasMaxLength(Tenant.PhoneMaxLength);
        builder.Property(tenant => tenant.NormalizedPhone).HasMaxLength(Tenant.PhoneMaxLength);
        builder.Property(tenant => tenant.Email).HasMaxLength(Tenant.EmailMaxLength);
        builder.Property(tenant => tenant.Gender).HasMaxLength(CodeLength);
        builder
            .Property(tenant => tenant.PermanentAddress)
            .HasMaxLength(Tenant.PermanentAddressMaxLength);
        builder.Property(tenant => tenant.Occupation).HasMaxLength(Tenant.OccupationMaxLength);
        builder
            .Property(tenant => tenant.WorkplaceOrSchool)
            .HasMaxLength(Tenant.WorkplaceOrSchoolMaxLength);
        builder.Property(tenant => tenant.Note).HasMaxLength(Tenant.NoteMaxLength);
        builder
            .Property(tenant => tenant.Status)
            .HasConversion(
                status => status.ToCanonicalValue(),
                value => TenantStatusExtensions.FromCanonicalValue(value)
            )
            .HasMaxLength(CodeLength)
            .IsRequired();
        builder.Property(tenant => tenant.Version).IsRowVersion();
        builder.OwnsOne(
            tenant => tenant.EmergencyContact,
            contact =>
            {
                contact
                    .Property(value => value.Name)
                    .HasColumnName("EmergencyContactName")
                    .HasMaxLength(EmergencyContact.NameMaxLength);
                contact
                    .Property(value => value.Relationship)
                    .HasColumnName("EmergencyContactRelationship")
                    .HasMaxLength(EmergencyContact.RelationshipMaxLength);
                contact
                    .Property(value => value.Phone)
                    .HasColumnName("EmergencyContactPhone")
                    .HasMaxLength(Tenant.PhoneMaxLength);
                contact
                    .Property(value => value.Email)
                    .HasColumnName("EmergencyContactEmail")
                    .HasMaxLength(Tenant.EmailMaxLength);
            }
        );
        builder.OwnsOne(
            tenant => tenant.IdentityDocument,
            document =>
            {
                document
                    .Property(value => value.Type)
                    .HasColumnName("IdentityDocumentType")
                    .HasMaxLength(CodeLength);
                document
                    .Property(value => value.Number)
                    .HasColumnName("IdentityDocumentNumber")
                    .HasMaxLength(IdentityDocument.NumberMaxLength);
                document
                    .Property(value => value.NormalizedNumber)
                    .HasColumnName("IdentityDocumentNormalizedNumber")
                    .HasMaxLength(IdentityDocument.NumberMaxLength);
                document
                    .Property(value => value.IssueDate)
                    .HasColumnName("IdentityDocumentIssueDate");
                document
                    .Property(value => value.IssuePlace)
                    .HasColumnName("IdentityDocumentIssuePlace")
                    .HasMaxLength(IdentityDocument.IssuePlaceMaxLength);
                // Unique across the whole management scope, inactive Tenants included.
                document
                    .HasIndex(value => value.NormalizedNumber)
                    .IsUnique()
                    .HasFilter("\"IdentityDocumentNormalizedNumber\" IS NOT NULL")
                    .HasDatabaseName(TenantConstraintNames.TenantDocumentNumberUnique);
            }
        );
        builder.Navigation(tenant => tenant.EmergencyContact).IsRequired(false);
        builder.Navigation(tenant => tenant.IdentityDocument).IsRequired(false);
        builder
            .HasMany(tenant => tenant.PropertyLinks)
            .WithOne()
            .HasForeignKey(link => link.TenantId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_TenantPropertyLinks_Tenants_TenantId");
        builder
            .HasMany(tenant => tenant.Attachments)
            .WithOne()
            .HasForeignKey(attachment => attachment.TenantId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_TenantAttachments_Tenants_TenantId");
        builder.HasIndex(tenant => new { tenant.NormalizedFullName, tenant.Id });
        builder.HasIndex(tenant => tenant.NormalizedPhone);
        builder
            .HasIndex(tenant => tenant.NormalizedFullName, "IX_Tenants_NormalizedFullName_Trigram")
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops");
        builder
            .HasIndex(tenant => tenant.NormalizedPhone, "IX_Tenants_NormalizedPhone_Trigram")
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops");
    }

    private static string Quoted(IEnumerable<string> values) =>
        string.Join(", ", values.Select(value => $"'{value}'"));
}
