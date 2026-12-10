using AiDocSearch.Data.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AiDocSearch.Data.Models.Configurations;

internal sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> b)
    {
        b.Property(x => x.OwnerId).HasMaxLength(256).IsRequired();
        b.Property(x => x.Path).HasMaxLength(450).IsRequired();
        b.Property(x => x.FileName).HasMaxLength(260).IsRequired();
        b.Property(x => x.ContentHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.FileType).HasMaxLength(16).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Metadata).HasColumnType("nvarchar(max)");
        b.HasIndex(x => x.OwnerId);
        b.HasIndex(x => new { x.OwnerId, x.Path }).IsUnique();
    }
}

internal sealed class ChunkConfiguration : IEntityTypeConfiguration<Chunk>
{
    public void Configure(EntityTypeBuilder<Chunk> b)
    {
        b.Property(x => x.OwnerId).HasMaxLength(256).IsRequired();
        b.Property(x => x.Content).HasColumnType("nvarchar(max)").IsRequired();
        b.Property(x => x.HeadingPath).HasMaxLength(1000);
        b.Property(x => x.ContentHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.EmbeddingModel).HasMaxLength(100);
        b.Property(x => x.Embedding).HasColumnType("vector(1536)");
        b.Property(x => x.Metadata).HasColumnType("nvarchar(max)");
        b.HasIndex(x => x.OwnerId);
        b.HasIndex(x => new { x.DocumentId, x.ChunkIndex });
        b.HasOne(x => x.Document).WithMany(d => d.Chunks).HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class IngestionJobConfiguration : IEntityTypeConfiguration<IngestionJob>
{
    public void Configure(EntityTypeBuilder<IngestionJob> b)
    {
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Error).HasMaxLength(4000);
        b.HasOne(x => x.Document).WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
    }
}
