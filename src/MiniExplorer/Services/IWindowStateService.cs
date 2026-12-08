using Com.MiniExplorer.Models;
using Microsoft.UI.Xaml;

namespace Com.MiniExplorer.Services;

public interface IWindowStateService
{
    void AttachAndRestore(Window window, WindowStateSettings state);

    WindowStateSettings CaptureState(Window window);
}
