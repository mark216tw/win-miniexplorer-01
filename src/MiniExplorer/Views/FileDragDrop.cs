using Com.MiniExplorer.Helpers;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.DataTransfer.DragDrop;

namespace Com.MiniExplorer.Views;

/// <summary>Shared by every place files can be dropped on: file list, folder rows, tree, tabs, path and bookmarks.</summary>
internal static class FileDragDrop
{
    private static DataPackageView? _externalData;
    private static IReadOnlyList<string> _externalPaths = [];

    /// <summary>The items being dragged out of this app, null when a drag comes from elsewhere.</summary>
    public static IReadOnlyList<string>? InternalPaths { get; set; }

    public static bool HasFiles(DragEventArgs e) => e.DataView.Contains(StandardDataFormats.StorageItems);

    public static async Task ReadExternalPathsAsync(DragEventArgs e)
    {
        var data = e.DataView;
        if (InternalPaths is not null || !HasFiles(e) || ReferenceEquals(data, _externalData))
        {
            return;
        }

        _externalData = data;
        _externalPaths = [];

        // Never hold a drag deferral while reading the items: the read can wait for the drag itself and freeze it.
        var paths = await GetPathsAsync(data);
        if (ReferenceEquals(data, _externalData))
        {
            _externalPaths = paths;
        }
    }

    /// <summary>Shows what dropping here would do. Leaves the event alone when it carries no files.</summary>
    public static void Over(DragEventArgs e, string destination)
    {
        if (!HasFiles(e))
        {
            return;
        }

        var operation = Resolve(e, destination);
        e.AcceptedOperation = operation;
        e.Handled = true;
        if (operation != DataPackageOperation.None && e.DragUIOverride is { } ui)
        {
            var verb = operation == DataPackageOperation.Move ? "移動到" : "複製到";
            ui.Caption = $"{verb}「{PathHelper.GetDisplayName(destination)}」";
        }
    }

    /// <returns>What to do, or null when the drop is not accepted.</returns>
    public static async Task<(IReadOnlyList<string> Paths, string Destination, bool IsMove)?> DropAsync(
        DragEventArgs e,
        string destination)
    {
        if (!HasFiles(e))
        {
            return null;
        }

        var operation = Resolve(e, destination);
        var internalPaths = InternalPaths;
        var data = e.DataView;
        e.Handled = true;

        // This app performs the move itself. Reporting "Move" would let the drag source delete
        // the originals even if the user cancels or skips items.
        e.AcceptedOperation = operation == DataPackageOperation.None ? DataPackageOperation.None : DataPackageOperation.Copy;
        if (operation == DataPackageOperation.None)
        {
            return null;
        }

        var paths = internalPaths ?? await GetPathsAsync(data);
        return paths.Count == 0 ? null : (paths, destination, operation == DataPackageOperation.Move);
    }

    private static DataPackageOperation Resolve(DragEventArgs e, string destination)
    {
        // Until the source paths are known the result is "copy", which never removes anything.
        var paths = InternalPaths ?? (ReferenceEquals(e.DataView, _externalData) ? _externalPaths : []);
        var operation = DropOperationResolver.Resolve(
            paths,
            destination,
            e.Modifiers.HasFlag(DragDropModifiers.Control),
            e.Modifiers.HasFlag(DragDropModifiers.Shift),
            e.AllowedOperations);

        return DropOperationResolver.IsPointless(paths, destination, operation == DataPackageOperation.Move)
            ? DataPackageOperation.None
            : operation;
    }

    private static async Task<IReadOnlyList<string>> GetPathsAsync(DataPackageView data)
    {
        var items = await data.GetStorageItemsAsync();
        return items.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
    }
}
