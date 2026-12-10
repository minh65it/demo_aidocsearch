using AiDocSearch.Common;

namespace AiDocSearch.Ingestion.Pipeline;

public static class OwnerMapper
{
    // Maps <root>/<owner>/... to (OwnerId, relative path). Files directly under the root have no owner and are ignored.
    public static (string OwnerId, string RelativePath)? Map(string rootFolder, string filePath, string sharedFolderName = OwnerIds.Shared)
    {
        var relative = Path.GetRelativePath(rootFolder, filePath);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)) return null;

        var segments = relative.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2) return null;

        var owner = segments[0].ToLowerInvariant();
        if (string.Equals(owner, sharedFolderName, StringComparison.OrdinalIgnoreCase)) owner = OwnerIds.Shared;
        return (owner, string.Join('/', segments.Skip(1)));
    }
}