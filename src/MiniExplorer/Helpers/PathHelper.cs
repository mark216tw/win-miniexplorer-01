using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Helpers;

public static class PathHelper
{
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    public static string GetDisplayName(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (trimmed.Length == 2 && trimmed[1] == ':')
        {
            return trimmed + Path.DirectorySeparatorChar;
        }

        var name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? path : name;
    }

    public static string? GetParentPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (trimmed.Length <= 2 && trimmed.EndsWith(':'))
        {
            return null;
        }

        return Directory.GetParent(trimmed)?.FullName;
    }

    public static IReadOnlyList<BreadcrumbSegment> BuildBreadcrumbs(string path)
    {
        var result = new List<BreadcrumbSegment>();
        if (string.IsNullOrWhiteSpace(path))
        {
            return result;
        }

        var normalized = Path.GetFullPath(path);
        var root = Path.GetPathRoot(normalized);
        if (string.IsNullOrEmpty(root))
        {
            return result;
        }

        result.Add(new BreadcrumbSegment
        {
            Name = root.TrimEnd(Path.DirectorySeparatorChar),
            FullPath = root
        });

        var remainder = normalized[root.Length..];
        if (string.IsNullOrEmpty(remainder))
        {
            return result;
        }

        var parts = remainder.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);

        var current = root;
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            result.Add(new BreadcrumbSegment
            {
                Name = part,
                FullPath = current
            });
        }

        return result;
    }

    public static bool IsSameOrInside(string? path, string folder)
    {
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(folder))
        {
            return false;
        }

        return (path.TrimEnd('\\', '/') + '\\').StartsWith(folder.TrimEnd('\\', '/') + '\\', StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var trimmed = name.Trim();
        if (trimmed is "." or "..")
        {
            return false;
        }

        return trimmed.IndexOfAny(InvalidFileNameChars) < 0;
    }

    public static string EnsureUniquePath(string targetPath)
    {
        if (!File.Exists(targetPath) && !Directory.Exists(targetPath))
        {
            return targetPath;
        }

        var directory = Path.GetDirectoryName(targetPath) ?? string.Empty;
        var isDirectory = Directory.Exists(targetPath);
        var baseName = isDirectory
            ? Path.GetFileName(targetPath)
            : Path.GetFileNameWithoutExtension(targetPath);
        var extension = isDirectory ? string.Empty : Path.GetExtension(targetPath);

        var index = 1;
        while (true)
        {
            var candidate = Path.Combine(directory, $"{baseName} ({index}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }

            index++;
        }
    }
}
