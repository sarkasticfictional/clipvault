using ClipVault.App.Models;
using ClipVault.App.Native;
using ClipVault.Core.Models;
using ClipVault.Core.Services;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;

namespace ClipVault.App;

public sealed partial class FloatingWidgetWindow : Window
{
    private readonly AppWindow _appWindow;
    private readonly OverlappedPresenter _presenter;
    private bool _isVisible;

    public IntPtr Hwnd { get; }
    public bool IsVisible => _isVisible;

    public FloatingWidgetWindow()
    {
        InitializeComponent();

        Hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(Hwnd);
        _appWindow = AppWindow.GetFromWindowId(windowId);
        _presenter = OverlappedPresenter.Create();
        _presenter.IsMinimizable = false;
        _presenter.IsMaximizable = false;
        _presenter.IsResizable = true;
        _presenter.SetBorderAndTitleBar(true, false);
        _appWindow.SetPresenter(_presenter);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(DragHeader);

        TrySetBackdrop();
        LoadSavedBounds();

        _appWindow.Closing += OnAppWindowClosing;
        _appWindow.Changed += OnAppWindowChanged;

        App.CurrentApp.HistoryStore.HistoryChanged += (_, _) =>
        {
            DispatcherQueue.TryEnqueue(RefreshItems);
        };

        var settings = App.CurrentApp.HistoryStore.Settings;
        AlwaysOnTopToggle.IsChecked = settings.WidgetAlwaysOnTop;
        _presenter.IsAlwaysOnTop = settings.WidgetAlwaysOnTop;

        RefreshItems();
    }

    private void TrySetBackdrop()
    {
        try
        {
            if (MicaController.IsSupported())
                SystemBackdrop = new MicaBackdrop();
            else if (DesktopAcrylicController.IsSupported())
                SystemBackdrop = new DesktopAcrylicBackdrop();
        }
        catch
        {
            // Fallback to solid Fluent surface
        }
    }

    public void ApplyTheme(ElementTheme theme)
    {
        RootGrid.RequestedTheme = theme;
    }

    public void ShowWidget()
    {
        var settings = App.CurrentApp.HistoryStore.Settings;
        AlwaysOnTopToggle.IsChecked = settings.WidgetAlwaysOnTop;
        _presenter.IsAlwaysOnTop = settings.WidgetAlwaysOnTop;

        ClampToVisibleScreen();
        RefreshItems();

        _appWindow.Show();
        Activate();
        _isVisible = true;

        // Smooth entrance fade animation
        var fade = new DoubleAnimation
        {
            From = 0.0,
            To = 1.0,
            Duration = new Duration(TimeSpan.FromMilliseconds(160)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(fade, RootGrid);
        Storyboard.SetTargetProperty(fade, "Opacity");
        var sb = new Storyboard();
        sb.Children.Add(fade);
        sb.Begin();

        SearchBox.Focus(FocusState.Programmatic);
    }

    public void HideWidget()
    {
        SaveCurrentBounds();
        _appWindow.Hide();
        _isVisible = false;
    }

    private void LoadSavedBounds()
    {
        var settings = App.CurrentApp.HistoryStore.Settings;
        int w = Math.Clamp(settings.WidgetWidth, 320, 900);
        int h = Math.Clamp(settings.WidgetHeight, 360, 1000);
        _appWindow.Resize(new SizeInt32(w, h));

        if (settings.WidgetX.HasValue && settings.WidgetY.HasValue)
        {
            _appWindow.Move(new PointInt32(settings.WidgetX.Value, settings.WidgetY.Value));
        }
        ClampToVisibleScreen();
    }

    private void ClampToVisibleScreen()
    {
        var pos = _appWindow.Position;
        var size = _appWindow.Size;

        var pt = new NativeMethods.POINT { X = pos.X + size.Width / 2, Y = pos.Y + size.Height / 2 };
        var monitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };

        if (NativeMethods.GetMonitorInfoW(monitor, ref info))
        {
            var work = info.rcWork;
            int maxX = Math.Max(work.Left, work.Right - size.Width);
            int maxY = Math.Max(work.Top, work.Bottom - size.Height);
            int clampedX = Math.Clamp(pos.X, work.Left, maxX);
            int clampedY = Math.Clamp(pos.Y, work.Top, maxY);

            if (clampedX != pos.X || clampedY != pos.Y)
            {
                _appWindow.Move(new PointInt32(clampedX, clampedY));
            }
        }
    }

    private async void SaveCurrentBounds()
    {
        try
        {
            var settings = App.CurrentApp.HistoryStore.Settings;
            var pos = _appWindow.Position;
            var size = _appWindow.Size;
            if (size.Width >= 300 && size.Height >= 300)
            {
                settings.WidgetX = pos.X;
                settings.WidgetY = pos.Y;
                settings.WidgetWidth = size.Width;
                settings.WidgetHeight = size.Height;
                await App.CurrentApp.Storage.SaveSettingsAsync(settings);
            }
        }
        catch
        {
            // Ignore transient bounds save issues
        }
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (args.DidPositionChange || args.DidSizeChange)
        {
            if (_isVisible)
            {
                SaveCurrentBounds();
            }
        }
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!App.CurrentApp.IsExiting)
        {
            args.Cancel = true;
            HideWidget();
        }
    }

    private void RefreshItems()
    {
        var filter = new SearchFilter { Query = SearchBox.Text ?? string.Empty };
        var filtered = SearchService.FilterHistory(App.CurrentApp.HistoryStore.Items, filter)
            .Take(40)
            .Select(i => new ClipboardItemViewModel(i, App.CurrentApp.Storage))
            .ToList();

        ItemsList.ItemsSource = filtered;
        CountText.Text = $"{filtered.Count} shown";
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshItems();

    private async void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            HideWidget();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Enter)
        {
            if (ItemsList.ItemsSource is IEnumerable<ClipboardItemViewModel> list)
            {
                var first = list.FirstOrDefault();
                if (first != null)
                {
                    e.Handled = true;
                    await PasteOrCopyItemAsync(first.Item);
                }
            }
        }
    }

    private async void ItemsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ClipboardItemViewModel vm)
        {
            await PasteOrCopyItemAsync(vm.Item);
        }
    }

    private async Task PasteOrCopyItemAsync(ClipboardItem item)
    {
        if (App.CurrentApp.HistoryStore.Settings.EnablePasteNow)
        {
            StatusText.Text = "Pasting…";
            bool pasted = await App.CurrentApp.ClipboardWriter.PasteNowAsync(item, HideWidget);
            if (!pasted)
            {
                StatusText.Text = "Copied to clipboard";
            }
        }
        else
        {
            await CopyAndOptionallyHideAsync(item);
        }
    }

    private async void QuickCopy_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id)
        {
            var item = App.CurrentApp.HistoryStore.Items.FirstOrDefault(i => i.Id == id);
            if (item != null) await CopyAndOptionallyHideAsync(item);
        }
    }

    private async void QuickPaste_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id)
        {
            var item = App.CurrentApp.HistoryStore.Items.FirstOrDefault(i => i.Id == id);
            if (item != null)
            {
                StatusText.Text = "Pasting…";
                await App.CurrentApp.ClipboardWriter.PasteNowAsync(item, HideWidget);
            }
        }
    }

    private async Task CopyAndOptionallyHideAsync(ClipboardItem item)
    {
        bool ok = await App.CurrentApp.ClipboardWriter.CopyItemAsync(item);
        StatusText.Text = ok ? "Copied to clipboard" : "Could not access clipboard";
        if (ok && App.CurrentApp.HistoryStore.Settings.WidgetHideOnCopy)
        {
            await Task.Delay(180);
            HideWidget();
        }
    }

    private async void AlwaysOnTopToggle_Click(object sender, RoutedEventArgs e)
    {
        bool onTop = AlwaysOnTopToggle.IsChecked == true;
        _presenter.IsAlwaysOnTop = onTop;
        var settings = App.CurrentApp.HistoryStore.Settings;
        settings.WidgetAlwaysOnTop = onTop;
        await App.CurrentApp.Storage.SaveSettingsAsync(settings);
    }

    private void OpenMainButton_Click(object sender, RoutedEventArgs e)
    {
        HideWidget();
        App.CurrentApp.ShowMainWindow();
    }

    private void HideButton_Click(object sender, RoutedEventArgs e) => HideWidget();
}
