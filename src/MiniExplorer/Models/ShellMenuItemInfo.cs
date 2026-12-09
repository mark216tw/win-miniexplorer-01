namespace Com.MiniExplorer.Models;

public sealed class ShellMenuItemInfo
{
    public uint CommandId { get; init; }

    public string DisplayName { get; init; } = string.Empty;

    public string Verb { get; init; } = string.Empty;

    public bool IsSeparator { get; init; }

    public bool IsEnabled { get; init; } = true;

    public bool HasSubMenu { get; init; }

    public IReadOnlyList<ShellMenuItemInfo> SubItems { get; init; } = [];

    public string MatchKey => !string.IsNullOrWhiteSpace(Verb) ? Verb : DisplayName;
}
