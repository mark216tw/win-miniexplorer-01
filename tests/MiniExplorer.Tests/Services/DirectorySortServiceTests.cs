using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Xunit;

namespace Com.MiniExplorer.Tests.Services;

public sealed class DirectorySortServiceTests
{
    [Fact]
    public void GetSortPreference_UnknownPath_ReturnsDefaultNameAscending()
    {
        var service = new DirectorySortService();

        var pref = service.GetSortPreference(@"C:\NonExistent\Folder");

        Assert.Equal(FileSortColumn.Name, pref.Column);
        Assert.Equal(FileSortDirection.Ascending, pref.Direction);
    }

    [Fact]
    public void SetAndGetSortPreference_NormalizesPathCaseAndTrailingSlash()
    {
        var service = new DirectorySortService();
        var changedCount = 0;
        service.PreferenceChanged += (_, _) => changedCount++;

        service.SetSortPreference(@"C:\Temp\Work\", FileSortColumn.DateModified, FileSortDirection.Descending);

        var pref = service.GetSortPreference(@"c:\temp\work");
        Assert.Equal(FileSortColumn.DateModified, pref.Column);
        Assert.Equal(FileSortDirection.Descending, pref.Direction);
        Assert.Equal(1, changedCount);

        // Setting identical values should not raise another change notification.
        service.SetSortPreference(@"C:\TEMP\WORK", FileSortColumn.DateModified, FileSortDirection.Descending);
        Assert.Equal(1, changedCount);
    }

    [Fact]
    public void LoadAndExport_PreservesRootAndSubdirectoryPreferences()
    {
        var service = new DirectorySortService();
        service.Load(new Dictionary<string, DirectorySortPreference>
        {
            [@"D:\"] = new() { Column = FileSortColumn.Size, Direction = FileSortDirection.Descending },
            [@"D:\Logs\"] = new() { Column = FileSortColumn.Type, Direction = FileSortDirection.None }
        });

        var rootPref = service.GetSortPreference(@"d:\");
        var logsPref = service.GetSortPreference(@"D:\logs");

        Assert.Equal(FileSortColumn.Size, rootPref.Column);
        Assert.Equal(FileSortDirection.Descending, rootPref.Direction);
        Assert.Equal(FileSortColumn.Type, logsPref.Column);
        Assert.Equal(FileSortDirection.None, logsPref.Direction);

        var exported = service.Export();
        Assert.Equal(2, exported.Count);
    }
}
