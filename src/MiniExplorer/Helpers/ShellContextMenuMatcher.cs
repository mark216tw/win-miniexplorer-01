using System.Text;
using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Helpers;

public static class ShellContextMenuMatcher
{
    private static readonly HashSet<string> BuiltInRedundantVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "open",
        "explore",
        "opennewtab",
        "opennewwindow",
        "opennewprocess",
        "cut",
        "copy",
        "paste",
        "delete",
        "rename",
        "properties",
        "link",
        "copyaspath"
    };

    private static readonly HashSet<string> BuiltInRedundantLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "開啟",
        "剪下",
        "複製",
        "貼上",
        "刪除",
        "重新命名",
        "內容",
        "建立捷徑",
        "複製為路徑",
        "在新視窗中開啟",
        "在新索引標籤中開啟",
        "Open",
        "Cut",
        "Copy",
        "Paste",
        "Delete",
        "Rename",
        "Properties",
        "Create shortcut",
        "Copy as path",
        "Open in new window",
        "Open in new tab"
    };

    public static string NormalizeMenuText(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return string.Empty;
        }

        // Remove accelerator tab suffix (e.g., "Copy\tCtrl+C")
        var tabIndex = rawText.IndexOf('\t');
        var text = tabIndex >= 0 ? rawText[..tabIndex] : rawText;

        // Remove Win32 '&' mnemonics while keeping literal "&&" as "&"
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '&')
            {
                if (i + 1 < text.Length && text[i + 1] == '&')
                {
                    sb.Append('&');
                    i++;
                }

                continue;
            }

            sb.Append(text[i]);
        }

        var cleaned = sb.ToString().Trim();

        // Strip trailing parenthetical mnemonic like "(&O)" or "(O)" commonly added in CJK Windows menus
        if (cleaned.Length >= 4 && cleaned.EndsWith(')'))
        {
            var openParen = cleaned.LastIndexOf('(');
            if (openParen > 0 && cleaned.Length - openParen <= 4)
            {
                var inside = cleaned[(openParen + 1)..^1];
                if (inside.Length == 1 && char.IsAsciiLetterOrDigit(inside[0]))
                {
                    cleaned = cleaned[..openParen].TrimEnd();
                }
            }
        }

        return cleaned;
    }

    public static bool IsBuiltInRedundant(ShellMenuItemInfo item)
    {
        if (item.IsSeparator)
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(item.Verb) && BuiltInRedundantVerbs.Contains(item.Verb.Trim()))
        {
            return true;
        }

        var normalizedName = NormalizeMenuText(item.DisplayName).TrimEnd('.', '…').Trim();
        return BuiltInRedundantLabels.Contains(normalizedName);
    }

    public static bool MatchesAny(ShellMenuItemInfo item, IReadOnlyCollection<string> configuredRules)
    {
        if (item.IsSeparator || configuredRules.Count == 0)
        {
            return false;
        }

        var normalizedName = NormalizeMenuText(item.DisplayName);
        var normalizedNameNoEllipsis = normalizedName.TrimEnd('.', '…').Trim();
        var verb = item.Verb.Trim();

        foreach (var rawRule in configuredRules)
        {
            if (string.IsNullOrWhiteSpace(rawRule))
            {
                continue;
            }

            var rule = rawRule.Trim();
            var normalizedRule = NormalizeMenuText(rule).TrimEnd('.', '…').Trim();
            if (string.IsNullOrWhiteSpace(normalizedRule))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(verb)
                && string.Equals(verb, rule, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.Equals(normalizedName, normalizedRule, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalizedNameNoEllipsis, normalizedRule, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (normalizedName.Contains(normalizedRule, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static List<string> NormalizeRules(IEnumerable<string>? rules)
    {
        if (rules is null)
        {
            return [];
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules)
        {
            var trimmed = rule?.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed) && seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }

        return result;
    }
}
