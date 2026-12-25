using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Com.MiniExplorer.Views.Controls;

// Editable path with completion, and the filter box that folds away in a narrow pane.
public sealed partial class ExplorerPaneControl
{
    private const double CompactBarWidth = 560;
    private const double FilterWidth = 180;
    private const double CompactFilterWidth = 140;

    private CancellationTokenSource? _suggestionCts;
    private bool _isFilterFocused;

    public void FocusAddressBar()
    {
        if (Pane?.SelectedTab is null)
        {
            return;
        }

        BreadcrumbContainer.Visibility = Visibility.Collapsed;
        PathEditBox.Visibility = Visibility.Visible;
        PathEditBox.Text = Pane.SelectedTab.CurrentPath;
        PathEditBox.UpdateLayout();
        PathEditBox.Focus(FocusState.Programmatic);
        FindDescendant<TextBox>(PathEditBox)?.SelectAll();
    }

    private async void OnPathTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
        {
            return;
        }

        _suggestionCts?.Cancel();
        var cts = new CancellationTokenSource();
        _suggestionCts = cts;
        var token = cts.Token;
        var text = sender.Text;
        var includeHidden = Pane?.SelectedTab?.ShowHiddenFiles == true;

        await RunSafeAsync(async () =>
        {
            var suggestions = await Task.Run(() => PathInput.GetSuggestions(text, includeHidden, token), token);
            if (!token.IsCancellationRequested && PathEditBox.Visibility == Visibility.Visible)
            {
                sender.ItemsSource = suggestions.Select(s => new PathSuggestion(s)).ToList();
            }
        }, "讀取路徑建議");
    }

    private async void OnPathQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (Pane?.SelectedTab is not { } tab)
        {
            return;
        }

        var path = PathInput.Expand((args.ChosenSuggestion as PathSuggestion)?.FullPath ?? args.QueryText);
        HidePathEditBox();
        FocusFileList();
        await RunSafeAsync(() => tab.NavigateAsync(path), "導覽至路徑");
    }

    private void OnPathEditBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // With the list open, the first Escape only closes it.
        if (e.Key == VirtualKey.Escape && !PathEditBox.IsSuggestionListOpen)
        {
            HidePathEditBox();
            FocusFileList();
            e.Handled = true;
        }
    }

    private void OnPathEditBoxLostFocus(object sender, RoutedEventArgs e)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (XamlRoot is null)
            {
                return;
            }

            for (var current = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
                current is not null;
                current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
            {
                if (ReferenceEquals(current, PathEditBox))
                {
                    return;
                }
            }

            HidePathEditBox();
        });
    }

    private void HidePathEditBox()
    {
        _suggestionCts?.Cancel();
        PathEditBox.ItemsSource = null;
        PathEditBox.IsSuggestionListOpen = false;
        PathEditBox.Visibility = Visibility.Collapsed;
        BreadcrumbContainer.Visibility = Visibility.Visible;
    }

    public void FocusFilterBox()
    {
        _isFilterFocused = true;
        UpdateFilterLayout();
        FilterBox.UpdateLayout();
        FilterBox.Focus(FocusState.Programmatic);
        FilterBox.SelectAll();
    }

    private void OnCompactFilterClick(object sender, RoutedEventArgs e) => FocusFilterBox();

    private void OnFilterBoxGotFocus(object sender, RoutedEventArgs e)
    {
        _isFilterFocused = true;
        UpdateFilterLayout();
    }

    private void OnFilterBoxLostFocus(object sender, RoutedEventArgs e)
    {
        _isFilterFocused = false;
        UpdateFilterLayout();
    }

    private void OnNavigationBarSizeChanged(object sender, SizeChangedEventArgs e) => UpdateFilterLayout();

    // A narrow pane gives the path the room: the filter shrinks to a button until it is used.
    private void UpdateFilterLayout()
    {
        var compact = NavigationBar.ActualWidth > 0 && NavigationBar.ActualWidth < CompactBarWidth;
        var inUse = _isFilterFocused || Pane?.SelectedTab?.HasActiveFilter == true;
        var showBox = !compact || inUse;

        FilterHost.Visibility = showBox ? Visibility.Visible : Visibility.Collapsed;
        FilterHost.Width = compact ? CompactFilterWidth : FilterWidth;
        CompactFilterButton.Visibility = showBox ? Visibility.Collapsed : Visibility.Visible;
    }
}
