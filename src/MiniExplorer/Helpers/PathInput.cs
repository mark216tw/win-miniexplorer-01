namespace Com.MiniExplorer.Helpers;

/// <summary>Turns what the user types in the address bar into a path, and suggests completions.</summary>
public static class PathInput
{
    public const int MaxSuggestions = 12;

    private static readonly char[] Separators = ['\\', '/'];

    public static string Expand(string? input)
    {
        var trimmed = (input ?? string.Empty).Trim().Trim('"').Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        var expanded = Environment.ExpandEnvironmentVariables(trimmed);

        // "C:" alone would mean the current directory of that drive.
        return expanded.Length == 2 && expanded[1] == ':' ? expanded + Path.DirectorySeparatorChar : expanded;
    }

    /// <summary>
    /// Completions keep the typed parent as it is, so "%AppData%\Mi" suggests "%AppData%\MiniExplorer".
    /// </summary>
    public static IReadOnlyList<string> GetSuggestions(string? input, bool includeHidden, CancellationToken cancellationToken = default)
    {
        var text = (input ?? string.Empty).TrimStart().TrimStart('"');
        if (text.Length == 0)
        {
            return [];
        }

        if (text[0] == '%' && text.IndexOf('%', 1) < 0)
        {
            var partialName = text[1..];
            return Environment.GetEnvironmentVariables().Keys
                .Cast<string>()
                .Where(name => name.StartsWith(partialName, StringComparison.OrdinalIgnoreCase)
                    && Directory.Exists(Environment.GetEnvironmentVariable(name)))
                .Order(StringComparer.OrdinalIgnoreCase)
                .Take(MaxSuggestions)
                .Select(name => $"%{name}%")
                .ToList();
        }

        var separator = text.LastIndexOfAny(Separators);
        if (separator < 0)
        {
            return [];
        }

        var typedParent = text[..(separator + 1)];
        var partial = text[(separator + 1)..];
        var parent = Expand(typedParent);
        if (!Path.IsPathFullyQualified(parent) || !Directory.Exists(parent))
        {
            return [];
        }

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = includeHidden ? FileAttributes.System : FileAttributes.Hidden | FileAttributes.System
        };

        try
        {
            var names = new List<string>();
            foreach (var directory in Directory.EnumerateDirectories(parent, "*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = Path.GetFileName(directory);
                if (name.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                {
                    names.Add(name);
                }
            }

            return names
                .Order(NaturalStringComparer.Instance)
                .Take(MaxSuggestions)
                .Select(name => typedParent + name)
                .ToList();
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }
}
