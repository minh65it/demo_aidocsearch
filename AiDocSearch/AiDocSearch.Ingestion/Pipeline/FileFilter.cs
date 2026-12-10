namespace AiDocSearch.Ingestion.Pipeline;

/// <summary>Ignores editor/Office lock and temp files that should never be ingested.</summary>
public static class FileFilter
{
    /// <summary>True for Office lock files (~$*), dotfiles and *.tmp.</summary>
    public static bool IsTemporary(string filePath)
    {
        var name = Path.GetFileName(filePath);
        return name.StartsWith("~$", StringComparison.Ordinal)
            || name.StartsWith('.')
            || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
    }
}