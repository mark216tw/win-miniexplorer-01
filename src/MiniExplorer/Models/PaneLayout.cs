namespace Com.MiniExplorer.Models;

public static class PaneLayout
{
    public const int MinPaneCount = 1;
    public const int MaxPaneCount = 3;

    public static int Normalize(int paneCount) => Normalize(paneCount, legacyDualPaneEnabled: false);

    public static int Normalize(int paneCount, bool legacyDualPaneEnabled)
    {
        if (paneCount is >= MinPaneCount and <= MaxPaneCount)
        {
            return paneCount;
        }

        return legacyDualPaneEnabled ? 2 : MinPaneCount;
    }

    public static int Next(int paneCount)
    {
        var current = Normalize(paneCount);
        return current >= MaxPaneCount ? MinPaneCount : current + 1;
    }

    public static int ResolveOtherPaneIndex(int sourceIndex, int paneCount)
    {
        var count = Normalize(paneCount);
        if (count <= 1)
        {
            return -1;
        }

        if (sourceIndex < 0 || sourceIndex >= count)
        {
            return 0;
        }

        return (sourceIndex + 1) % count;
    }
}
