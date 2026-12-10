using AiDocSearch.Data.Entities;
using AiDocSearch.Data.Models.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AiDocSearch.Data
{
    /// <summary>EF Core context: ASP.NET Identity tables plus documents, chunks and ingestion jobs. Mappings live in IEntityTypeConfiguration classes.</summary>
    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser>(options)
    {
        /// <summary>Source files (one row per owner + path), including soft-deleted ones.</summary>
        public DbSet<Document> Documents => Set<Document>();
        /// <summary>Text chunks with embeddings; every row repeats OwnerId so SQL filters need no join.</summary>
        public DbSet<Chunk> Chunks => Set<Chunk>();
        /// <summary>Audit/queue records of ingestion runs per document.</summary>
        public DbSet<IngestionJob> IngestionJobs => Set<IngestionJob>();

        /// <summary>Applies Identity's model, then every configuration class found in this assembly.</summary>
        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
        }
    }
}
