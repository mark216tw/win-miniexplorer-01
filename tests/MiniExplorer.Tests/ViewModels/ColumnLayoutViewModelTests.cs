using Com.MiniExplorer.Models;
using Com.MiniExplorer.ViewModels;
using Xunit;

namespace Com.MiniExplorer.Tests.ViewModels;

public sealed class ColumnLayoutViewModelTests
{
    [Fact]
    public void MoveColumn_ReordersAndRaisesEvent()
    {
        var vm = new ColumnLayoutViewModel();
        var raised = false;
        vm.ColumnOrderChanged += (_, _) => raised = true;

        var moved = vm.MoveColumn(FileSortColumn.Size, 1);

        Assert.True(moved);
        Assert.True(raised);
        Assert.Equal(
            [FileSortColumn.Name, FileSortColumn.Size, FileSortColumn.DateModified, FileSortColumn.Type],
            vm.ColumnOrder);
    }

    [Fact]
    public void MoveColumn_SameIndex_ReturnsFalseAndDoesNotRaiseEvent()
    {
        var vm = new ColumnLayoutViewModel();
        var raised = false;
        vm.ColumnOrderChanged += (_, _) => raised = true;

        var moved = vm.MoveColumn(FileSortColumn.DateModified, 1);

        Assert.False(moved);
        Assert.False(raised);
    }

    [Fact]
    public void LoadFrom_NormalizesDuplicatesAndMissingColumns()
    {
        var vm = new ColumnLayoutViewModel();
        var settings = new ColumnWidthsSettings
        {
            NameWidth = 300,
            ColumnOrder = [FileSortColumn.Type, FileSortColumn.Type, FileSortColumn.Size]
        };

        vm.LoadFrom(settings);

        Assert.Equal(300, vm.NameWidth);
        Assert.Equal(
            [FileSortColumn.Type, FileSortColumn.Size, FileSortColumn.Name, FileSortColumn.DateModified],
            vm.ColumnOrder);
    }

    [Fact]
    public void Export_IncludesCurrentColumnOrder()
    {
        var vm = new ColumnLayoutViewModel();
        vm.MoveColumn(FileSortColumn.Name, 3);

        var exported = vm.Export();

        Assert.Equal(
            [FileSortColumn.DateModified, FileSortColumn.Type, FileSortColumn.Size, FileSortColumn.Name],
            exported.ColumnOrder);
    }

    [Fact]
    public void SetColumnVisible_HidesAndShowsNonNameColumns()
    {
        var vm = new ColumnLayoutViewModel();
        var raisedCount = 0;
        vm.ColumnVisibilityChanged += (_, _) => raisedCount++;

        Assert.True(vm.SetColumnVisible(FileSortColumn.Type, false));
        Assert.False(vm.IsTypeVisible);
        Assert.False(vm.IsColumnVisible(FileSortColumn.Type));
        Assert.Equal(1, raisedCount);

        Assert.False(vm.SetColumnVisible(FileSortColumn.Type, false));
        Assert.Equal(1, raisedCount);

        Assert.True(vm.SetColumnVisible(FileSortColumn.Type, true));
        Assert.True(vm.IsTypeVisible);
        Assert.Equal(2, raisedCount);
    }

    [Fact]
    public void SetColumnVisible_NameColumnCannotBeHidden()
    {
        var vm = new ColumnLayoutViewModel();
        var raised = false;
        vm.ColumnVisibilityChanged += (_, _) => raised = true;

        Assert.False(vm.SetColumnVisible(FileSortColumn.Name, false));
        Assert.True(vm.IsNameVisible);
        Assert.True(vm.IsColumnVisible(FileSortColumn.Name));
        Assert.False(raised);
    }

    [Fact]
    public void LoadFrom_And_Export_PreserveHiddenColumns_AndIgnoreName()
    {
        var vm = new ColumnLayoutViewModel();
        var settings = new ColumnWidthsSettings
        {
            HiddenColumns = [FileSortColumn.Name, FileSortColumn.Size, FileSortColumn.Size, FileSortColumn.DateModified]
        };

        vm.LoadFrom(settings);

        Assert.True(vm.IsNameVisible);
        Assert.False(vm.IsDateModifiedVisible);
        Assert.True(vm.IsTypeVisible);
        Assert.False(vm.IsSizeVisible);

        var exported = vm.Export();
        Assert.Equal([FileSortColumn.DateModified, FileSortColumn.Size], exported.HiddenColumns);

        Assert.True(vm.ShowAllColumns());
        Assert.True(vm.IsDateModifiedVisible);
        Assert.True(vm.IsSizeVisible);
        Assert.Empty(vm.Export().HiddenColumns);
    }
}
