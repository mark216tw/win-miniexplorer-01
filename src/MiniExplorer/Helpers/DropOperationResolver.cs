using Windows.ApplicationModel.DataTransfer;

namespace Com.MiniExplorer.Helpers;

/// <summary>
/// Windows drag-and-drop convention: move within a drive, copy across drives; Ctrl forces copy, Shift forces move.
/// </summary>
public static class DropOperationResolver
{
    /// <summary>True for a folder dropped into itself, or a move to the folder the items are already in.</summary>
    public static bool IsPointless(IReadOnlyList<string> sourcePaths, string destinationDirectory, bool isMove)
    {
        if (sourcePaths.Count == 0)
        {
            return false;
        }

        var destination = WithSeparator(destinationDirectory);
        return sourcePaths.Any(p => destination.StartsWith(WithSeparator(p), StringComparison.OrdinalIgnoreCase))
            || (isMove && sourcePaths.All(p => string.Equals(
                WithSeparator(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(p)) ?? string.Empty),
                destination,
                StringComparison.OrdinalIgnoreCase)));
    }

    private static string WithSeparator(string path) =>
        Path.TrimEndingDirectorySeparator(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

    public static DataPackageOperation Resolve(
        IReadOnlyList<string> sourcePaths,
        string destinationDirectory,
        bool isCtrlDown,
        bool isShiftDown,
        DataPackageOperation allowedOperations)
    {
        bool move;
        if (isCtrlDown)
        {
            move = false;
        }
        else if (isShiftDown)
        {
            move = true;
        }
        else
        {
            var root = Path.GetPathRoot(destinationDirectory);
            move = sourcePaths.Count > 0 && sourcePaths.All(p =>
                string.Equals(Path.GetPathRoot(p), root, StringComparison.OrdinalIgnoreCase));
        }

        // A source that only offers copying must never have its originals removed.
        return move && allowedOperations.HasFlag(DataPackageOperation.Move)
            ? DataPackageOperation.Move
            : DataPackageOperation.Copy;
    }
}
