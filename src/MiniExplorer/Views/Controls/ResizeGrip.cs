using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Com.MiniExplorer.Views.Controls;

public sealed class ResizeGrip : Grid
{
    private readonly Border _indicator;
    private bool _isDragging;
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
            Width = 2,
            CornerRadius = new CornerRadius(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, 4, 0, 4),
            Opacity = 0.0
        };
        Children.Add(_indicator);

        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);

        PointerEntered += OnPointerEntered;
        PointerExited += OnPointerExited;
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += OnPointerCaptureLost;
    }

    public event EventHandler? DragStarted;

    public event EventHandler<double>? DragDelta;

    public event EventHandler? DragCompleted;

    private void UpdateIndicatorVisual(bool hovered, bool dragging)
    {
        var key = dragging ? "AppAccentBrush" : "AppBorderBrush";
        if (Application.Current.Resources.TryGetValue(key, out var obj) && obj is Brush brush)
        {
            _indicator.Background = brush;
        }

        _indicator.Opacity = dragging ? 1.0 : hovered ? 0.85 : 0.0;
    }

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDragging)
        {
            UpdateIndicatorVisual(hovered: true, dragging: false);
        }
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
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
