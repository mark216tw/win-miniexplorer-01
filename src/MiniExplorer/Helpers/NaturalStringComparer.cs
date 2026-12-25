using System.Runtime.InteropServices;

namespace Com.MiniExplorer.Helpers;

/// <summary>Orders names like Windows File Explorer: digits compare by value, so "2" sorts before "10".</summary>
public sealed class NaturalStringComparer : IComparer<string>
{
    public static readonly NaturalStringComparer Instance = new();

    private NaturalStringComparer()
    {
    }

    public int Compare(string? x, string? y)
    {
        if (x is null || y is null)
        {
            return string.CompareOrdinal(x, y);
        }

        var result = StrCmpLogicalW(x, y);
        return result != 0 ? result : string.CompareOrdinal(x, y);
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int StrCmpLogicalW(string x, string y);
}
