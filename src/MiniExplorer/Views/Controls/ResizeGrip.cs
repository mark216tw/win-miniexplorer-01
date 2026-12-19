using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Com.MiniExplorer.Views.Controls;

public sealed class ResizeGrip : Grid
{
    public static readonly DependencyProperty ShowIndicatorLineProperty = DependencyProperty.Register(
        nameof(ShowIndicatorLine),
        typeof(bool),
        typeof(ResizeGrip),
        new PropertyMetadata(true, OnShowIndicatorLineChanged));

    private readonly Border _indicator;
    private bool _isDragging;
    private bool _isHovered;
    private double _dragStartX;
    private uint _capturedPointerId;

    public ResizeGrip()
    {
        Width = 6;
        Background = new SolidColorBrush(Colors.Transparent);
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Stretch;

        _indicator = new Border
        {
            Width = 1,
            CornerRadius = new CornerRadius(0.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, 3, 0, 3),
            Opacity = 1.0
        };
        Children.Add(_indicator);

        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);

        Loaded += (_, _) => UpdateIndicatorVisual(_isHovered, _isDragging);
        ActualThemeChanged += (_, _) => UpdateIndicatorVisual(_isHovered, _isDragging);
        PointerEntered += OnPointerEntered;
        PointerExited += OnPointerExited;
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += OnPointerCaptureLost;
    }

    public bool ShowIndicatorLine
    {
        get => (bool)GetValue(ShowIndicatorLineProperty);
        set => SetValue(ShowIndicatorLineProperty, value);
    }

    public event EventHandler? DragStarted;

    public event EventHandler<double>? DragDelta;

    public event EventHandler? DragCompleted;

    private static void OnShowIndicatorLineChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var grip = (ResizeGrip)d;
        grip.UpdateIndicatorVisual(grip._isHovered, grip._isDragging);
    }

    private void UpdateIndicatorVisual(bool hovered, bool dragging)
    {
        if (!ShowIndicatorLine)
        {
            _indicator.Visibility = Visibility.Collapsed;
            return;
        }

        _indicator.Visibility = Visibility.Visible;
        var key = dragging ? "AppAccentBrush" : "AppBorderBrush";
        var brush = ResolveThemeBrush(key);
        if (brush is not null)
        {
            _indicator.Background = brush;
        }

        _indicator.Width = dragging || hovered ? 2 : 1;
        _indicator.Opacity = 1.0;
    }

    private Brush? ResolveThemeBrush(string key)
    {
        var themeKey = ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        var merged = Application.Current.Resources.MergedDictionaries;
        for (var i = merged.Count - 1; i >= 0; i--)
        {
            if (merged[i].ThemeDictionaries.TryGetValue(themeKey, out var tdObj)
                && tdObj is ResourceDictionary themeDict
                && themeDict.TryGetValue(key, out var res)
                && res is Brush themedBrush)
            {
                return themedBrush;
            }
        }

        return Application.Current.Resources.TryGetValue(key, out var obj) && obj is Brush brush
            ? brush
            : null;
    }

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isHovered = true;
        if (!_isDragging)
        {
            UpdateIndicatorVisual(hovered: true, dragging: false);
        }
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isHovered = false;
        if (!_isDragging)
        {
            UpdateIndicatorVisual(hovered: false, dragging: false);
        }
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(null);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isDragging = true;
        _dragStartX = point.Position.X;
        _capturedPointerId = e.Pointer.PointerId;
        CapturePointer(e.Pointer);
        UpdateIndicatorVisual(hovered: true, dragging: true);
        DragStarted?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging || e.Pointer.PointerId != _capturedPointerId)
        {
            return;
        }

        var currentX = e.GetCurrentPoint(null).Position.X;
        var totalDelta = currentX - _dragStartX;
        DragDelta?.Invoke(this, totalDelta);
        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging || e.Pointer.PointerId != _capturedPointerId)
        {
            return;
        }

        EndDrag(e.Pointer);
        e.Handled = true;
    }

    private void OnPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (_isDragging)
        {
            EndDrag(pointer: null);
        }
    }

    private void EndDrag(Pointer? pointer)
    {
        _isDragging = false;
        if (pointer is not null)
        {
            ReleasePointerCapture(pointer);
        }

        UpdateIndicatorVisual(hovered: false, dragging: false);
        DragCompleted?.Invoke(this, EventArgs.Empty);
    }
}
