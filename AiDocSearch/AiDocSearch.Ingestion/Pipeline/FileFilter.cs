namespace AiDocSearch.Ingestion.Pipeline;

public static class FileFilter
{
    public static bool IsTemporary(string filePath)
    {
        var name = Path.GetFileName(filePath);
        return name.StartsWith("~$", StringComparison.Ordinal)
            || name.StartsWith('.')
            || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
    }
}