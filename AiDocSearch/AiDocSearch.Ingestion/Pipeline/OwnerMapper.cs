using AiDocSearch.Common;

namespace AiDocSearch.Ingestion.Pipeline;

/// <summary>Maps file paths to owners; the owner is derived solely from the top-level folder, which is the basis of per-user isolation.</summary>
public static class OwnerMapper
{
    // Maps <root>/<owner>/... to (OwnerId, relative path). Files directly under the root have no owner and are ignored.
    /// <summary>
    /// Returns the lower-case owner folder (or "_shared" for the shared folder) and the '/'-separated path below it,
    /// or null for paths outside the root or directly in it.
    /// </summary>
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