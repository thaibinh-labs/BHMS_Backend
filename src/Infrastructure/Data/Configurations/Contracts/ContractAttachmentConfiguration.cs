using BHMS_Backend.Domain.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Contracts;

internal sealed class ContractAttachmentConfiguration : IEntityTypeConfiguration<ContractAttachment>
{
    public void Configure(EntityTypeBuilder<ContractAttachment> builder)
    {
        builder.ToTable(
            "ContractAttachments",
            table =>
                table.HasCheckConstraint(
                    "CK_ContractAttachments_Size",
                    $"\"Size\" BETWEEN 1 AND {ContractAttachment.MaxSize}"
                )
        );
        builder.HasKey(attachment => attachment.Id);
        builder
            .Property(attachment => attachment.ContentType)
            .IsRequired()
            .HasMaxLength(ContractAttachment.ContentTypeMaxLength);
        builder
            .Property(attachment => attachment.BlobKey)
            .IsRequired()
            .HasMaxLength(ContractAttachment.BlobKeyMaxLength);
        builder
            .HasOne<Contract>()
            .WithMany()
            .HasForeignKey(attachment => attachment.ContractId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ContractAttachments_Contracts_ContractId");
        builder.HasIndex(attachment => new { attachment.ContractId, attachment.UploadedAt });
    }
}
