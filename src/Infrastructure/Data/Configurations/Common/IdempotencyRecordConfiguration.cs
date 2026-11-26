using BHMS_Backend.Infrastructure.Idempotency;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BHMS_Backend.Infrastructure.Data.Configurations.Common;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecords");
        builder.HasKey(record => record.Id);
        builder.Property(record => record.KeyDigest).HasMaxLength(32);
        builder.Property(record => record.IntentDigest).HasMaxLength(32);
        builder.Property(record => record.DigestKeyId).HasMaxLength(32);
        builder.Property(record => record.ResponseLocation).HasMaxLength(512);
        builder.HasIndex(record => new { record.ActorId, record.KeyDigest }).IsUnique();
        builder.HasIndex(record => record.ReceiptExpiresAt);
    }
}
