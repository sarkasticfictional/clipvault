using ClipVault.App.Models;
using ClipVault.App.Native;
using ClipVault.Core.Models;
using ClipVault.Core.Services;
using ClipVault.Core.Storage;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace ClipVault.App;

public sealed partial class MainWindow : Window
{
    private readonly AppWindow _appWindow;
    private ClipboardContentType? _selectedCategory;
    private bool _pinnedOnly;
    private bool _favoritesOnly;
    private DateFilterMode _dateFilter = DateFilterMode.AnyTime;

    public IntPtr Hwnd { get; }

    public MainWindow()
    {
        InitializeComponent();

        Hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(Hwnd);
        _appWindow = AppWindow.GetFromWindowId(windowId);
        _appWindow.Resize(new SizeInt32(980, 680));

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "ClipVault.ico");
        if (File.Exists(iconPath))
        {
            _appWindow.SetIcon(iconPath);
        }

        // Use standard native Windows title bar and caption buttons
        ExtendsContentIntoTitleBar = false;
        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsMinimizable = true;
            presenter.IsMaximizable = true;
            presenter.IsResizable = true;
            presenter.SetBorderAndTitleBar(true, true);
        }
        RootGrid.ActualThemeChanged += (_, _) => UpdateTitleBarColors();
        TrySetBackdrop();
        UpdateTitleBarColors();

        _appWindow.Closing += OnAppWindowClosing;

        SnippetStudioSection.StatusMessageRequested += (_, msg) => ShowToast(msg);
        SettingsSection.StatusMessageRequested += (_, msg) => ShowToast(msg);

        App.CurrentApp.HistoryStore.HistoryChanged += (_, _) =>
            DispatcherQueue.TryEnqueue(RefreshHistoryList);
        App.CurrentApp.Hotkeys.RegistrationStatusChanged += (_, _) =>
            DispatcherQueue.TryEnqueue(SyncAlerts);

        SyncMonitoringStatus();
        SyncAlerts();
        PrivacyInfoBar.IsOpen = !App.CurrentApp.HistoryStore.Settings.PrivacyNoticeDismissed;
        RefreshHistoryList();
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
        UpdateTitleBarColors();
    }

    private void UpdateTitleBarColors()
    {
        bool isDark = RootGrid.ActualTheme == ElementTheme.Dark;
        int darkAttr = isDark ? 1 : 0;
        try
        {
            NativeMethods.DwmSetWindowAttribute(Hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkAttr, sizeof(int));
        }
        catch { }

        if (!AppWindowTitleBar.IsCustomizationSupported()) return;

        var tb = _appWindow.TitleBar;
        if (isDark)
        {
            var bg = Color.FromArgb(255, 32, 32, 32);
            tb.BackgroundColor = bg;
            tb.InactiveBackgroundColor = bg;
            tb.ForegroundColor = Colors.White;
            tb.InactiveForegroundColor = Color.FromArgb(255, 160, 160, 160);
            tb.ButtonBackgroundColor = bg;
            tb.ButtonForegroundColor = Colors.White;
            tb.ButtonHoverBackgroundColor = Color.FromArgb(255, 58, 58, 58);
            tb.ButtonHoverForegroundColor = Colors.White;
            tb.ButtonPressedBackgroundColor = Color.FromArgb(255, 76, 76, 76);
            tb.ButtonPressedForegroundColor = Colors.White;
            tb.ButtonInactiveBackgroundColor = bg;
            tb.ButtonInactiveForegroundColor = Color.FromArgb(255, 160, 160, 160);
        }
        else
        {
            var bg = Color.FromArgb(255, 243, 243, 243);
            var fg = Color.FromArgb(255, 25, 25, 25);
            tb.BackgroundColor = bg;
            tb.InactiveBackgroundColor = bg;
            tb.ForegroundColor = fg;
            tb.InactiveForegroundColor = Color.FromArgb(255, 110, 110, 110);
            tb.ButtonBackgroundColor = bg;
            tb.ButtonForegroundColor = fg;
            tb.ButtonHoverBackgroundColor = Color.FromArgb(255, 224, 224, 224);
            tb.ButtonHoverForegroundColor = Colors.Black;
            tb.ButtonPressedBackgroundColor = Color.FromArgb(255, 204, 204, 204);
            tb.ButtonPressedForegroundColor = Colors.Black;
            tb.ButtonInactiveBackgroundColor = bg;
            tb.ButtonInactiveForegroundColor = Color.FromArgb(255, 110, 110, 110);
        }
    }

    public void ShowAndFocus(bool openSettings = false)
    {
        _appWindow.Show();
        if (_appWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Minimized)
        {
            p.Restore();
        }
        Activate();
        if (openSettings)
        {
            SwitchSection("Settings");
        }
    }

    public void SyncMonitoringStatus()
    {
        bool paused = App.CurrentApp.ClipboardMonitor.IsPaused || !App.CurrentApp.HistoryStore.Settings.MonitoringEnabled;
        MonitoringPill.IsChecked = paused;
        MonitoringIcon.Glyph = paused ? "\uE768" : "\uE769";
        ToolTipService.SetToolTip(MonitoringPill, paused ? "Monitoring paused (click to resume)" : "Monitoring active (click to pause)");
    }

    private void SyncAlerts()
    {
        if (App.CurrentApp.Storage.LastHistoryLoadRecoveredFromCorruption &&
            !string.IsNullOrWhiteSpace(App.CurrentApp.Storage.LastRecoveryMessage))
        {
            AlertInfoBar.Severity = InfoBarSeverity.Warning;
            AlertInfoBar.Title = "History File Recovered";
            AlertInfoBar.Message = App.CurrentApp.Storage.LastRecoveryMessage;
            AlertInfoBar.IsOpen = true;
            return;
        }

        var widgetStatus = App.CurrentApp.Hotkeys.WidgetStatus;
        if (!widgetStatus.Succeeded && !string.IsNullOrWhiteSpace(widgetStatus.WarningMessage))
        {
            AlertInfoBar.Severity = InfoBarSeverity.Warning;
            AlertInfoBar.Title = "Global Shortcut Unavailable";
            AlertInfoBar.Message = widgetStatus.WarningMessage;
            AlertInfoBar.IsOpen = true;
            return;
        }

        var mainStatus = App.CurrentApp.Hotkeys.MainWindowStatus;
        if (!mainStatus.Succeeded && !string.IsNullOrWhiteSpace(mainStatus.WarningMessage))
        {
            AlertInfoBar.Severity = InfoBarSeverity.Warning;
            AlertInfoBar.Title = "Global Shortcut Unavailable";
            AlertInfoBar.Message = mainStatus.WarningMessage;
            AlertInfoBar.IsOpen = true;
            return;
        }

        AlertInfoBar.IsOpen = false;
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!App.CurrentApp.IsExiting && App.CurrentApp.HistoryStore.Settings.MinimizeToTray)
        {
            args.Cancel = true;
            _appWindow.Hide();
        }
        else if (!App.CurrentApp.IsExiting)
        {
            App.CurrentApp.ShutdownApplication();
        }
    }

    private void SwitchSection(string section)
    {
        HistorySection.Visibility = section == "History" ? Visibility.Visible : Visibility.Collapsed;
        SnippetStudioSection.Visibility = section == "Snippets" ? Visibility.Visible : Visibility.Collapsed;
        SettingsSection.Visibility = section == "Settings" ? Visibility.Visible : Visibility.Collapsed;

        NavHistoryBtn.IsChecked = section == "History";
        NavSnippetsBtn.IsChecked = section == "Snippets";
        NavSettingsBtn.IsChecked = section == "Settings";

        if (section == "Settings")
        {
            SettingsSection.LoadFromSettings();
        }
        else if (section == "Snippets")
        {
            SnippetStudioSection.RefreshAll();
        }
        else
        {
            RefreshHistoryList();
        }
    }

    private void RefreshHistoryList()
    {
        var filter = new SearchFilter
        {
            Query = GlobalSearchBox.Text ?? string.Empty,
            ContentType = _selectedCategory,
            PinnedOnly = _pinnedOnly,
            FavoritesOnly = _favoritesOnly,
            DateFilter = _dateFilter
        };

        var items = SearchService.FilterHistory(App.CurrentApp.HistoryStore.Items, filter)
            .Select(i => new ClipboardItemViewModel(i, App.CurrentApp.Storage))
            .ToList();

        HistoryListView.ItemsSource = items;
        EmptyHistoryPanel.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var total = App.CurrentApp.HistoryStore.Items.Count;
        var pinned = App.CurrentApp.HistoryStore.Items.Count(i => i.IsPinned);
        FooterSummaryText.Text = $"{items.Count} shown • {total} total ({pinned} pinned)";
    }

    private void ShowToast(string message)
    {
        StatusToastText.Text = message;
    }

    private ClipboardItem? FindItem(object sender)
    {
        var id = sender switch
        {
            FrameworkElement fe => fe.Tag as string,
            _ => null
        };
        if (string.IsNullOrEmpty(id)) return null;
        return App.CurrentApp.HistoryStore.Items.FirstOrDefault(i => i.Id == id);
    }

    // --- Header & Navigation handlers ---
    private void NavHistoryBtn_Click(object sender, RoutedEventArgs e) => SwitchSection("History");
    private void NavSnippetsBtn_Click(object sender, RoutedEventArgs e) => SwitchSection("Snippets");
    private void NavSettingsBtn_Click(object sender, RoutedEventArgs e) => SwitchSection("Settings");
    private void SettingsHeaderBtn_Click(object sender, RoutedEventArgs e) => SwitchSection("Settings");
    private void OpenWidgetHeaderBtn_Click(object sender, RoutedEventArgs e) => App.CurrentApp.ToggleFloatingWidget();

    private void MonitoringPill_Click(object sender, RoutedEventArgs e)
    {
        App.CurrentApp.ToggleMonitoringPause();
        ShowToast(App.CurrentApp.ClipboardMonitor.IsPaused ? "Clipboard monitoring paused" : "Clipboard monitoring active");
    }

    private async void PrivacyInfoBar_Closed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        var s = App.CurrentApp.HistoryStore.Settings;
        s.PrivacyNoticeDismissed = true;
        await App.CurrentApp.Storage.SaveSettingsAsync(s);
    }

    private void GlobalSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (HistorySection.Visibility == Visibility.Visible)
            RefreshHistoryList();
    }

    // --- Filter handlers ---
    private void CategoryFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton clicked) return;

        foreach (var child in CategoryFilterBar.Children.OfType<ToggleButton>())
        {
            child.IsChecked = child == clicked;
        }

        var tag = clicked.Tag as string;
        _pinnedOnly = tag == "Pinned";
        _selectedCategory = tag switch
        {
            "PlainText" => ClipboardContentType.PlainText,
            "Image" => ClipboardContentType.Image,
            "Url" => ClipboardContentType.Url,
            "Files" => ClipboardContentType.Files,
            "CodeSnippet" => ClipboardContentType.CodeSnippet,
            _ => null
        };

        RefreshHistoryList();
    }

    private void FavoritesFilterToggle_Click(object sender, RoutedEventArgs e)
    {
        _favoritesOnly = FavoritesFilterToggle.IsChecked == true;
        RefreshHistoryList();
    }

    private void DateFilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _dateFilter = DateFilterCombo.SelectedIndex switch
        {
            1 => DateFilterMode.Today,
            2 => DateFilterMode.Last7Days,
            3 => DateFilterMode.Last30Days,
            _ => DateFilterMode.AnyTime
        };
        if (HistoryListView != null) RefreshHistoryList();
    }

    // --- Item Action handlers ---
    private async void HistoryListView_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ClipboardItemViewModel vm)
        {
            bool ok = await App.CurrentApp.ClipboardWriter.CopyItemAsync(vm.Item);
            ShowToast(ok ? $"Copied \"{vm.Title}\" to clipboard" : "Failed to write to clipboard");
        }
    }

    private async void CopyItem_Click(object sender, RoutedEventArgs e)
    {
        var item = FindItem(sender);
        if (item == null) return;
        bool ok = await App.CurrentApp.ClipboardWriter.CopyItemAsync(item);
        ShowToast(ok ? $"Copied \"{item.Title}\" to clipboard" : "Failed to write to clipboard");
    }

    private async void PasteItem_Click(object sender, RoutedEventArgs e)
    {
        var item = FindItem(sender);
        if (item == null) return;
        if (!App.CurrentApp.HistoryStore.Settings.EnablePasteNow)
        {
            await App.CurrentApp.ClipboardWriter.CopyItemAsync(item);
            ShowToast("Paste Now is disabled in Settings — item copied to clipboard instead.");
            return;
        }

        await App.CurrentApp.ClipboardWriter.PasteNowAsync(item, () => _appWindow.Hide());
    }

    private async void PinItem_Click(object sender, RoutedEventArgs e)
    {
        var item = FindItem(sender);
        if (item == null) return;
        await App.CurrentApp.HistoryStore.TogglePinAsync(item.Id);
        ShowToast(item.IsPinned ? $"Pinned \"{item.Title}\"" : $"Unpinned \"{item.Title}\"");
    }

    private async void FavoriteItem_Click(object sender, RoutedEventArgs e)
    {
        var item = FindItem(sender);
        if (item == null) return;
        await App.CurrentApp.HistoryStore.ToggleFavoriteAsync(item.Id);
    }

    private async void EditItem_Click(object sender, RoutedEventArgs e)
    {
        var item = FindItem(sender);
        if (item == null) return;

        var titleBox = new TextBox { Header = "Title", Text = item.Title };
        var textBox = new TextBox
        {
            Header = "Content",
            Text = item.TextContent ?? string.Empty,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 180,
            MaxHeight = 360
        };

        var panel = new StackPanel { Spacing = 10, MinWidth = 460 };
        panel.Children.Add(titleBox);
        panel.Children.Add(textBox);

        var dialog = new ContentDialog
        {
            Title = "Edit Clipboard Item",
            Content = panel,
            PrimaryButtonText = "Save Changes",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await App.CurrentApp.HistoryStore.UpdateTextAsync(item.Id, textBox.Text, titleBox.Text);
            ShowToast($"Updated \"{titleBox.Text}\"");
        }
    }

    private async void SaveAsSnippet_Click(object sender, RoutedEventArgs e)
    {
        var item = FindItem(sender);
        if (item == null || string.IsNullOrWhiteSpace(item.TextContent)) return;
        SwitchSection("Snippets");
        await SnippetStudioSection.ShowSnippetDialogAsync(prefillContent: item.TextContent, prefillTitle: item.Title);
    }

    private async void DeleteItem_Click(object sender, RoutedEventArgs e)
    {
        var item = FindItem(sender);
        if (item == null) return;
        await App.CurrentApp.HistoryStore.DeleteItemAsync(item.Id);
        ShowToast($"Deleted \"{item.Title}\"");
    }

    private async void DetailsItem_Click(object sender, RoutedEventArgs e)
    {
        var item = FindItem(sender);
        if (item == null) return;

        var panel = new StackPanel { Spacing = 10, MinWidth = 480 };
        panel.Children.Add(new TextBlock
        {
            Text = $"Type: {item.ContentType}  •  Size: {LocalStorageService.FormatBytes(item.ByteSize)}  •  Copied: {item.CreatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}",
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });

        if (!string.IsNullOrWhiteSpace(item.SourceApp))
        {
            panel.Children.Add(new TextBlock
            {
                Text = $"Source application: {item.SourceApp}",
                FontSize = 12,
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
        }

        if (item.ContentType == ClipboardContentType.Image)
        {
            var imgPath = App.CurrentApp.Storage.ResolveImagePath(item.ImageFileName);
            if (!string.IsNullOrEmpty(imgPath) && File.Exists(imgPath))
            {
                panel.Children.Add(new TextBlock
                {
                    Text = $"Dimensions: {item.ImageWidth} × {item.ImageHeight} ({item.ImageFormat})",
                    FontSize = 12
                });

                var img = new Image
                {
                    Source = new BitmapImage(new Uri(imgPath)),
                    MaxHeight = 260,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                panel.Children.Add(img);

                var ocrOutputBox = new TextBox
                {
                    Header = "Extracted Text (Local Windows OCR)",
                    Text = item.OcrText ?? string.Empty,
                    IsReadOnly = true,
                    AcceptsReturn = true,
                    TextWrapping = TextWrapping.Wrap,
                    MinHeight = 80,
                    MaxHeight = 160,
                    PlaceholderText = "Click 'Extract Text (OCR)' to run local Windows OCR on this image."
                };

                var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                var ocrBtn = new Button { Content = "Extract Text (OCR)" };
                var copyOcrBtn = new Button { Content = "Copy OCR Text", IsEnabled = !string.IsNullOrWhiteSpace(item.OcrText) };
                var saveImgBtn = new Button { Content = "Save Image As..." };

                ocrBtn.Click += async (_, _) =>
                {
                    ocrBtn.IsEnabled = false;
                    ocrBtn.Content = "Running OCR...";
                    var res = await App.CurrentApp.Ocr.ExtractTextFromFileAsync(imgPath);
                    ocrBtn.Content = "Extract Text (OCR)";
                    ocrBtn.IsEnabled = true;

                    if (res.Success && !string.IsNullOrWhiteSpace(res.Text))
                    {
                        ocrOutputBox.Text = res.Text;
                        copyOcrBtn.IsEnabled = true;
                        await App.CurrentApp.HistoryStore.UpdateOcrTextAsync(item.Id, res.Text);
                    }
                    else
                    {
                        ocrOutputBox.Text = res.ErrorMessage ?? "No text detected.";
                    }
                };

                copyOcrBtn.Click += async (_, _) =>
                {
                    if (!string.IsNullOrWhiteSpace(ocrOutputBox.Text))
                    {
                        await App.CurrentApp.ClipboardWriter.CopyTextAsync(ocrOutputBox.Text);
                        ShowToast("Copied OCR text to clipboard");
                    }
                };

                saveImgBtn.Click += async (_, _) =>
                {
                    var picker = new FileSavePicker { SuggestedFileName = $"ClipVault-Image-{item.CreatedAtUtc.ToLocalTime():yyyyMMdd-HHmmss}" };
                    picker.FileTypeChoices.Add("PNG Image", new[] { ".png" });
                    InitializeWithWindow.Initialize(picker, Hwnd);
                    var dest = await picker.PickSaveFileAsync();
                    if (dest != null)
                    {
                        await App.CurrentApp.Images.CopyImageFileToAsync(imgPath, dest.Path);
                        ShowToast($"Saved image to {dest.Name}");
                    }
                };

                btnRow.Children.Add(ocrBtn);
                btnRow.Children.Add(copyOcrBtn);
                btnRow.Children.Add(saveImgBtn);
                panel.Children.Add(btnRow);
                panel.Children.Add(ocrOutputBox);
            }
        }
        else if (item.ContentType == ClipboardContentType.Files)
        {
            panel.Children.Add(new TextBox
            {
                Header = $"Copied File Paths ({item.FilePaths.Count})",
                Text = string.Join(Environment.NewLine, item.FilePaths),
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 260
            });
        }
        else
        {
            panel.Children.Add(new TextBox
            {
                Header = "Full Content",
                Text = item.TextContent ?? string.Empty,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 160,
                MaxHeight = 320
            });
        }

        var dialog = new ContentDialog
        {
            Title = item.Title,
            Content = new ScrollViewer { Content = panel, MaxHeight = 520 },
            PrimaryButtonText = "Copy",
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await App.CurrentApp.ClipboardWriter.CopyItemAsync(item);
            ShowToast($"Copied \"{item.Title}\" to clipboard");
        }
    }
}
