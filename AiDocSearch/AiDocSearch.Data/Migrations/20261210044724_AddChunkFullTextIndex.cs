using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiDocSearch.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddChunkFullTextIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Full-text is unavailable on LocalDB user instances; skip there (search falls back to vector-only).
            migrationBuilder.Sql("""
                BEGIN TRY
                    IF NOT EXISTS (SELECT 1 FROM sys.fulltext_catalogs WHERE name = 'AiDocSearchCatalog')
                        EXEC('CREATE FULLTEXT CATALOG AiDocSearchCatalog');
                    EXEC('CREATE FULLTEXT INDEX ON dbo.Chunks(Content LANGUAGE 1033) KEY INDEX PK_Chunks ON AiDocSearchCatalog WITH CHANGE_TRACKING AUTO');
                END TRY
                BEGIN CATCH
                    PRINT 'Full-text index not created: ' + ERROR_MESSAGE();
                END CATCH
                """, suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM sys.fulltext_indexes WHERE object_id = OBJECT_ID('dbo.Chunks')) EXEC('DROP FULLTEXT INDEX ON dbo.Chunks');
                IF EXISTS (SELECT 1 FROM sys.fulltext_catalogs WHERE name = 'AiDocSearchCatalog') EXEC('DROP FULLTEXT CATALOG AiDocSearchCatalog');
                """, suppressTransaction: true);
        }
    }
}



