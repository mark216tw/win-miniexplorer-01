using Com.MiniExplorer.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class ColumnLayoutViewModel : ObservableObject
{
    public const double MinNameWidth = 100;
    public const double MaxNameWidth = 1200;
    public const double MinDateModifiedWidth = 80;
    public const double MaxDateModifiedWidth = 400;
    public const double MinTypeWidth = 60;
    public const double MaxTypeWidth = 400;
    public const double MinSizeWidth = 60;
    public const double MaxSizeWidth = 300;

    private static readonly FileSortColumn[] DefaultOrder =
    [
        FileSortColumn.Name,
        FileSortColumn.DateModified,
        FileSortColumn.Type,
        FileSortColumn.Size
    ];

    private List<FileSortColumn> _columnOrder = [.. DefaultOrder];
    private HashSet<FileSortColumn> _hiddenColumns = [];

    public event EventHandler? ColumnOrderChanged;
    public event EventHandler? ColumnVisibilityChanged;

    [ObservableProperty]
    public partial double NameWidth { get; set; } = 280;

    [ObservableProperty]
    public partial double DateModifiedWidth { get; set; } = 132;

    [ObservableProperty]
    public partial double TypeWidth { get; set; } = 108;

    [ObservableProperty]
    public partial double SizeWidth { get; set; } = 88;

    public IReadOnlyList<FileSortColumn> ColumnOrder => _columnOrder;

    public IReadOnlyCollection<FileSortColumn> HiddenColumns => _hiddenColumns;

    public bool IsNameVisible => true;

    public bool IsDateModifiedVisible => !_hiddenColumns.Contains(FileSortColumn.DateModified);

    public bool IsTypeVisible => !_hiddenColumns.Contains(FileSortColumn.Type);

    public bool IsSizeVisible => !_hiddenColumns.Contains(FileSortColumn.Size);

    public static List<FileSortColumn> NormalizeColumnOrder(IEnumerable<FileSortColumn>? order)
    {
        var result = new List<FileSortColumn>(DefaultOrder.Length);
        if (order is not null)
        {
            foreach (var column in order)
            {
                if (Enum.IsDefined(column) && !result.Contains(column))
                {
                    result.Add(column);
                }
            }
        }

        foreach (var column in DefaultOrder)
        {
            if (!result.Contains(column))
            {
                result.Add(column);
            }
        }

        return result;
    }

    public static List<FileSortColumn> NormalizeHiddenColumns(IEnumerable<FileSortColumn>? hidden)
    {
        var result = new List<FileSortColumn>();
        if (hidden is null)
        {
            return result;
        }

        foreach (var column in hidden)
        {
            if (Enum.IsDefined(column) && column != FileSortColumn.Name && !result.Contains(column))
            {
                result.Add(column);
            }
        }

        result.Sort();
        return result;
    }

    public bool IsColumnVisible(FileSortColumn column) =>
        column == FileSortColumn.Name || !_hiddenColumns.Contains(column);

    public bool SetColumnVisible(FileSortColumn column, bool isVisible)
    {
        if (column == FileSortColumn.Name)
        {
            return false;
        }

        var changed = isVisible ? _hiddenColumns.Remove(column) : _hiddenColumns.Add(column);
        if (!changed)
        {
            return false;
        }

        NotifyColumnVisibilityChanged(column);
        ColumnVisibilityChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool ShowAllColumns()
    {
        if (_hiddenColumns.Count == 0)
        {
            return false;
        }

        _hiddenColumns.Clear();
        OnPropertyChanged(nameof(IsDateModifiedVisible));
        OnPropertyChanged(nameof(IsTypeVisible));
        OnPropertyChanged(nameof(IsSizeVisible));
        OnPropertyChanged(nameof(HiddenColumns));
        ColumnVisibilityChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void NotifyColumnVisibilityChanged(FileSortColumn column)
    {
        var propertyName = column switch
        {
            FileSortColumn.DateModified => nameof(IsDateModifiedVisible),
            FileSortColumn.Type => nameof(IsTypeVisible),
            FileSortColumn.Size => nameof(IsSizeVisible),
            _ => null
        };

        if (propertyName is not null)
        {
            OnPropertyChanged(propertyName);
        }

        OnPropertyChanged(nameof(HiddenColumns));
    }

    public int GetColumnIndex(FileSortColumn column) => _columnOrder.IndexOf(column);

    public double GetColumnWidth(FileSortColumn column) => column switch
    {
        FileSortColumn.Name => NameWidth,
        FileSortColumn.DateModified => DateModifiedWidth,
        FileSortColumn.Type => TypeWidth,
        FileSortColumn.Size => SizeWidth,
        _ => 100
    };

    public bool MoveColumn(FileSortColumn column, int targetIndex)
    {
        var sourceIndex = _columnOrder.IndexOf(column);
        if (sourceIndex < 0)
        {
            return false;
        }

        var clampedTarget = Math.Clamp(targetIndex, 0, _columnOrder.Count - 1);
        if (clampedTarget == sourceIndex)
        {
            return false;
        }

        _columnOrder.RemoveAt(sourceIndex);
        _columnOrder.Insert(clampedTarget, column);
        OnPropertyChanged(nameof(ColumnOrder));
        ColumnOrderChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void LoadFrom(ColumnWidthsSettings? settings)
    {
        if (settings is null)
        {
            return;
        }

        NameWidth = Math.Clamp(settings.NameWidth, MinNameWidth, MaxNameWidth);
        DateModifiedWidth = Math.Clamp(settings.DateModifiedWidth, MinDateModifiedWidth, MaxDateModifiedWidth);
        TypeWidth = Math.Clamp(settings.TypeWidth, MinTypeWidth, MaxTypeWidth);
        SizeWidth = Math.Clamp(settings.SizeWidth, MinSizeWidth, MaxSizeWidth);

        var normalized = NormalizeColumnOrder(settings.ColumnOrder);
        if (!_columnOrder.SequenceEqual(normalized))
        {
            _columnOrder = normalized;
            OnPropertyChanged(nameof(ColumnOrder));
            ColumnOrderChanged?.Invoke(this, EventArgs.Empty);
        }

        var normalizedHidden = NormalizeHiddenColumns(settings.HiddenColumns);
        if (!_hiddenColumns.SetEquals(normalizedHidden))
        {
            _hiddenColumns = [.. normalizedHidden];
            OnPropertyChanged(nameof(IsDateModifiedVisible));
            OnPropertyChanged(nameof(IsTypeVisible));
            OnPropertyChanged(nameof(IsSizeVisible));
            OnPropertyChanged(nameof(HiddenColumns));
            ColumnVisibilityChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ColumnWidthsSettings Export() => new()
    {
        NameWidth = Math.Clamp(NameWidth, MinNameWidth, MaxNameWidth),
        DateModifiedWidth = Math.Clamp(DateModifiedWidth, MinDateModifiedWidth, MaxDateModifiedWidth),
        TypeWidth = Math.Clamp(TypeWidth, MinTypeWidth, MaxTypeWidth),
        SizeWidth = Math.Clamp(SizeWidth, MinSizeWidth, MaxSizeWidth),
        ColumnOrder = [.. _columnOrder],
        HiddenColumns = NormalizeHiddenColumns(_hiddenColumns)
    };
}
