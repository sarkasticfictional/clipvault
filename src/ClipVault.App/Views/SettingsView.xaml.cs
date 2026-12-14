using System.Diagnostics;
using ClipVault.Core.Models;
using ClipVault.Core.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using Windows.System;
using WinRT.Interop;

namespace ClipVault.App.Views;

public sealed partial class SettingsView : UserControl
{
    private bool _isLoading;

    public event EventHandler<string>? StatusMessageRequested;

    public SettingsView()
    {
        InitializeComponent();
        LoadFromSettings();

        App.CurrentApp.Hotkeys.RegistrationStatusChanged += (_, _) =>
            DispatcherQueue.TryEnqueue(RefreshHotkeyStatus);
        App.CurrentApp.HistoryStore.HistoryChanged += (_, _) =>
            DispatcherQueue.TryEnqueue(RefreshStorageStats);
    }

    public void LoadFromSettings()
    {
        _isLoading = true;
        try
        {
            var s = App.CurrentApp.HistoryStore.Settings;

            LaunchAtStartupToggle.IsOn = App.CurrentApp.Startup.IsEnabled();
            MinimizeToTrayToggle.IsOn = s.MinimizeToTray;
            StartMinimizedToggle.IsOn = s.StartMinimized;
            WidgetAlwaysOnTopToggle.IsOn = s.WidgetAlwaysOnTop;
            WidgetHideOnCopyToggle.IsOn = s.WidgetHideOnCopy;
            EnablePasteNowToggle.IsOn = s.EnablePasteNow;

            ThemeCombo.SelectedIndex = s.Theme switch
            {
                AppThemeMode.Light => 1,
                AppThemeMode.Dark => 2,
                _ => 0
            };

            WidgetShortcutBox.Text = s.OpenWidgetShortcut.DisplayText;
            MainShortcutBox.Text = s.OpenMainWindowShortcut.DisplayText;

            MonitoringEnabledToggle.IsOn = s.MonitoringEnabled;
            DetectDuplicatesToggle.IsOn = s.DetectDuplicates;
            CaptureTextCheck.IsChecked = s.CaptureText;
            CaptureUrlsCheck.IsChecked = s.CaptureUrls;
            CaptureCodeCheck.IsChecked = s.CaptureCode;
            CaptureHtmlCheck.IsChecked = s.CaptureHtml;
            CaptureImagesCheck.IsChecked = s.CaptureImages;
            CaptureFilesCheck.IsChecked = s.CaptureFiles;

            ExpirationCombo.SelectedIndex = s.ExpirationMode switch
            {
                ExpirationMode.Days1 => 1,
                ExpirationMode.Days7 => 2,
                ExpirationMode.Days30 => 3,
                ExpirationMode.Days90 => 4,
                ExpirationMode.Days180 => 5,
                ExpirationMode.Custom => 6,
                _ => 0
            };
            CustomDaysPanel.Visibility = s.ExpirationMode == ExpirationMode.Custom ? Visibility.Visible : Visibility.Collapsed;
            CustomDaysBox.Value = Math.Max(1, s.CustomExpirationDays);
            ProtectPinnedToggle.IsOn = s.ProtectPinnedFromExpiration;
            MaxImageStorageBox.Value = Math.Max(0, s.MaxImageStorageMb);

            PauseMonitoringToggle.IsOn = App.CurrentApp.ClipboardMonitor.IsPaused;
            DisableImageRecordingToggle.IsOn = s.DisableImageRecording;
            SecureOverwriteToggle.IsOn = s.SecureOverwriteOnDelete;

            RefreshExcludedAppsList();
            RefreshHotkeyStatus();
            RefreshStorageStats();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void RefreshHotkeyStatus()
    {
        var w = App.CurrentApp.Hotkeys.WidgetStatus;
        if (!string.IsNullOrWhiteSpace(w.WarningMessage))
        {
            WidgetShortcutInfoBar.Severity = w.Succeeded ? InfoBarSeverity.Informational : InfoBarSeverity.Warning;
            WidgetShortcutInfoBar.Title = w.Succeeded ? "Shortcut Active" : "Shortcut Conflict Detected";
            WidgetShortcutInfoBar.Message = w.WarningMessage;
            WidgetShortcutInfoBar.IsOpen = true;
        }
        else
        {
            WidgetShortcutInfoBar.Severity = InfoBarSeverity.Success;
            WidgetShortcutInfoBar.Title = "Shortcut Active";
            WidgetShortcutInfoBar.Message = $"{w.ShortcutDisplay} is registered globally.";
            WidgetShortcutInfoBar.IsOpen = true;
        }

        var m = App.CurrentApp.Hotkeys.MainWindowStatus;
        if (!m.Succeeded && !string.IsNullOrWhiteSpace(m.WarningMessage))
        {
            MainShortcutInfoBar.Severity = InfoBarSeverity.Warning;
            MainShortcutInfoBar.Title = "Shortcut Conflict Detected";
            MainShortcutInfoBar.Message = m.WarningMessage;
            MainShortcutInfoBar.IsOpen = true;
        }
        else
        {
            MainShortcutInfoBar.Severity = InfoBarSeverity.Success;
            MainShortcutInfoBar.Title = "Shortcut Active";
            MainShortcutInfoBar.Message = $"{m.ShortcutDisplay} is registered globally.";
            MainShortcutInfoBar.IsOpen = true;
        }
    }

    public void RefreshStorageStats()
    {
        var stats = App.CurrentApp.Storage.GetStorageStats(
            App.CurrentApp.HistoryStore.Items,
            App.CurrentApp.Snippets.Snippets.Count);

        StorageSummaryText.Text = $"Total Storage Used: {LocalStorageService.FormatBytes(stats.TotalBytes)}";
        StorageBreakdownText.Text =
            $"{stats.TotalItems} history items ({stats.PinnedItems} pinned, {stats.ImageItems} images) • {stats.SnippetCount} snippets  |  " +
            $"History: {LocalStorageService.FormatBytes(stats.HistoryBytes)} • Images: {LocalStorageService.FormatBytes(stats.ImagesBytes)} • Backups: {LocalStorageService.FormatBytes(stats.BackupsBytes)}";
        StoragePathText.Text = $"Local data folder: {stats.BaseDirectory}";
    }

    private void RefreshExcludedAppsList()
    {
        ExcludedAppsList.Items.Clear();
        foreach (var appName in App.CurrentApp.HistoryStore.Settings.ExcludedApplications.OrderBy(a => a))
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(new TextBlock { Text = appName, VerticalAlignment = VerticalAlignment.Center });

            var removeBtn = new Button { Content = "Remove", Tag = appName, Padding = new Thickness(8, 3, 8, 3) };
            removeBtn.Click += async (s, _) =>
            {
                if (s is Button b && b.Tag is string name)
                {
                    var settings = App.CurrentApp.HistoryStore.Settings;
                    settings.ExcludedApplications.RemoveAll(a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
                    await App.CurrentApp.HistoryStore.UpdateSettingsAsync(settings);
                    RefreshExcludedAppsList();
                }
            };
            Grid.SetColumn(removeBtn, 1);
            row.Children.Add(removeBtn);

            ExcludedAppsList.Items.Add(row);
        }
    }

    private async Task SaveSettingsFromUiAsync()
    {
        if (_isLoading) return;
        var s = App.CurrentApp.HistoryStore.Settings;

        s.LaunchAtStartup = LaunchAtStartupToggle.IsOn;
        s.MinimizeToTray = MinimizeToTrayToggle.IsOn;
        s.StartMinimized = StartMinimizedToggle.IsOn;
        s.WidgetAlwaysOnTop = WidgetAlwaysOnTopToggle.IsOn;
        s.WidgetHideOnCopy = WidgetHideOnCopyToggle.IsOn;
        s.EnablePasteNow = EnablePasteNowToggle.IsOn;
        s.MonitoringEnabled = MonitoringEnabledToggle.IsOn;
        s.DetectDuplicates = DetectDuplicatesToggle.IsOn;
        s.CaptureText = CaptureTextCheck.IsChecked == true;
        s.CaptureUrls = CaptureUrlsCheck.IsChecked == true;
        s.CaptureCode = CaptureCodeCheck.IsChecked == true;
        s.CaptureHtml = CaptureHtmlCheck.IsChecked == true;
        s.CaptureImages = CaptureImagesCheck.IsChecked == true;
        s.CaptureFiles = CaptureFilesCheck.IsChecked == true;
        s.ProtectPinnedFromExpiration = ProtectPinnedToggle.IsOn;
        s.DisableImageRecording = DisableImageRecordingToggle.IsOn;
        s.SecureOverwriteOnDelete = SecureOverwriteToggle.IsOn;

        App.CurrentApp.Startup.SetEnabled(s.LaunchAtStartup, startMinimized: s.StartMinimized);
        await App.CurrentApp.HistoryStore.UpdateSettingsAsync(s);
    }

    private async void SettingToggle_Changed(object sender, RoutedEventArgs e) => await SaveSettingsFromUiAsync();
    private async void FormatCheck_Click(object sender, RoutedEventArgs e) => await SaveSettingsFromUiAsync();

    private void PauseMonitoringToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        App.CurrentApp.ClipboardMonitor.IsPaused = PauseMonitoringToggle.IsOn;
        App.CurrentApp.MainWin?.SyncMonitoringStatus();
    }

    private async void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        var s = App.CurrentApp.HistoryStore.Settings;
        s.Theme = ThemeCombo.SelectedIndex switch
        {
            1 => AppThemeMode.Light,
            2 => AppThemeMode.Dark,
            _ => AppThemeMode.System
        };
        await App.CurrentApp.HistoryStore.UpdateSettingsAsync(s);
    }

    private async void ExpirationCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        var s = App.CurrentApp.HistoryStore.Settings;
        s.ExpirationMode = ExpirationCombo.SelectedIndex switch
        {
            1 => ExpirationMode.Days1,
            2 => ExpirationMode.Days7,
            3 => ExpirationMode.Days30,
            4 => ExpirationMode.Days90,
            5 => ExpirationMode.Days180,
            6 => ExpirationMode.Custom,
            _ => ExpirationMode.Never
        };
        CustomDaysPanel.Visibility = s.ExpirationMode == ExpirationMode.Custom ? Visibility.Visible : Visibility.Collapsed;
        await App.CurrentApp.HistoryStore.UpdateSettingsAsync(s);
        RefreshStorageStats();
    }

    private async void CustomDaysBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_isLoading || double.IsNaN(args.NewValue)) return;
        var s = App.CurrentApp.HistoryStore.Settings;
        s.CustomExpirationDays = Math.Max(1, (int)Math.Round(args.NewValue));
        await App.CurrentApp.HistoryStore.UpdateSettingsAsync(s);
    }

    private async void MaxImageStorageBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_isLoading || double.IsNaN(args.NewValue)) return;
        var s = App.CurrentApp.HistoryStore.Settings;
        s.MaxImageStorageMb = Math.Max(0, (int)Math.Round(args.NewValue));
        await App.CurrentApp.HistoryStore.UpdateSettingsAsync(s);
        RefreshStorageStats();
    }

    private async void SetWidgetAltSpace_Click(object sender, RoutedEventArgs e) => await UpdateWidgetShortcutAsync(ShortcutBinding.AltSpace());
    private async void SetWidgetAltShiftV_Click(object sender, RoutedEventArgs e) => await UpdateWidgetShortcutAsync(ShortcutBinding.AltShiftV());
    private async void SetWidgetCtrlAltV_Click(object sender, RoutedEventArgs e) => await UpdateWidgetShortcutAsync(ShortcutBinding.CtrlAltV());
    private async void SetMainCtrlShiftV_Click(object sender, RoutedEventArgs e) => await UpdateMainShortcutAsync(ShortcutBinding.CtrlShiftV());

    private async void RecordWidgetShortcutBtn_Click(object sender, RoutedEventArgs e)
    {
        var recorded = await ShowShortcutRecorderDialogAsync("Floating Widget Shortcut");
        if (recorded != null) await UpdateWidgetShortcutAsync(recorded);
    }

    private async void RecordMainShortcutBtn_Click(object sender, RoutedEventArgs e)
    {
        var recorded = await ShowShortcutRecorderDialogAsync("Main Window Shortcut");
        if (recorded != null) await UpdateMainShortcutAsync(recorded);
    }

    private async Task UpdateWidgetShortcutAsync(ShortcutBinding binding)
    {
        var s = App.CurrentApp.HistoryStore.Settings;
        s.OpenWidgetShortcut = binding;
        WidgetShortcutBox.Text = binding.DisplayText;
        await App.CurrentApp.HistoryStore.UpdateSettingsAsync(s);
        RefreshHotkeyStatus();
    }

    private async Task UpdateMainShortcutAsync(ShortcutBinding binding)
    {
        var s = App.CurrentApp.HistoryStore.Settings;
        s.OpenMainWindowShortcut = binding;
        MainShortcutBox.Text = binding.DisplayText;
        await App.CurrentApp.HistoryStore.UpdateSettingsAsync(s);
        RefreshHotkeyStatus();
    }

    private async Task<ShortcutBinding?> ShowShortcutRecorderDialogAsync(string title)
    {
        var ctrlCheck = new CheckBox { Content = "Ctrl", IsChecked = true };
        var altCheck = new CheckBox { Content = "Alt", IsChecked = true };
        var shiftCheck = new CheckBox { Content = "Shift", IsChecked = false };

        var keys = new List<(string Name, uint Vk)> { ("Space", 0x20) };
        for (char c = 'A'; c <= 'Z'; c++) keys.Add((c.ToString(), (uint)c));
        for (char c = '0'; c <= '9'; c++) keys.Add((c.ToString(), (uint)c));
        for (int f = 1; f <= 12; f++) keys.Add(($"F{f}", (uint)(0x6F + f)));

        var keyCombo = new ComboBox
        {
            Header = "Key",
            ItemsSource = keys.Select(k => k.Name).ToList(),
            SelectedItem = "V",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var modPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        modPanel.Children.Add(ctrlCheck);
        modPanel.Children.Add(altCheck);
        modPanel.Children.Add(shiftCheck);

        var root = new StackPanel { Spacing = 12, MinWidth = 320 };
        root.Children.Add(new TextBlock { Text = "Select at least one modifier key and a primary key:", TextWrapping = TextWrapping.Wrap });
        root.Children.Add(modPanel);
        root.Children.Add(keyCombo);

        var dialog = new ContentDialog
        {
            Title = title,
            Content = root,
            PrimaryButtonText = "Apply Shortcut",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            uint mods = 0;
            if (ctrlCheck.IsChecked == true) mods |= ShortcutBinding.ModControl;
            if (altCheck.IsChecked == true) mods |= ShortcutBinding.ModAlt;
            if (shiftCheck.IsChecked == true) mods |= ShortcutBinding.ModShift;

            if (mods == 0 || keyCombo.SelectedIndex < 0)
            {
                StatusMessageRequested?.Invoke(this, "Please select at least one modifier key (Ctrl, Alt, or Shift).");
                return null;
            }

            uint vk = keys[keyCombo.SelectedIndex].Vk;
            return new ShortcutBinding
            {
                Modifiers = mods,
                VirtualKey = vk,
                DisplayText = ShortcutBinding.FormatDisplay(mods, vk),
                IsEnabled = true
            };
        }

        return null;
    }

    private async void AddExcludedApp_Click(object sender, RoutedEventArgs e)
    {
        var name = NewExcludedAppBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        name = Path.GetFileNameWithoutExtension(name);

        var s = App.CurrentApp.HistoryStore.Settings;
        if (!s.ExcludedApplications.Any(a => a.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            s.ExcludedApplications.Add(name);
            await App.CurrentApp.HistoryStore.UpdateSettingsAsync(s);
            RefreshExcludedAppsList();
            StatusMessageRequested?.Invoke(this, $"Added '{name}' to excluded applications.");
        }
        NewExcludedAppBox.Text = string.Empty;
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = App.CurrentApp.Storage.BaseDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusMessageRequested?.Invoke(this, $"Could not open folder: {ex.Message}");
        }
    }

    private async void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        var path = await App.CurrentApp.HistoryStore.BackupAsync();
        RefreshStorageStats();
        StatusMessageRequested?.Invoke(this, $"Backup saved to {Path.GetFileName(path)}");
    }

    private async void RestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".json");
        InitializeWithWindow.Initialize(picker, App.CurrentApp.MainWin!.Hwnd);
        var file = await picker.PickSingleFileAsync();
        if (file == null) return;

        var confirm = new ContentDialog
        {
            Title = "Restore from backup?",
            Content = $"Restoring '{file.Name}' will replace your current clipboard history list. Continue?",
            PrimaryButtonText = "Restore",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await confirm.ShowAsync() == ContentDialogResult.Primary)
        {
            try
            {
                await App.CurrentApp.HistoryStore.RestoreAsync(file.Path);
                RefreshStorageStats();
                StatusMessageRequested?.Invoke(this, $"Restored history from {file.Name}");
            }
            catch (Exception ex)
            {
                StatusMessageRequested?.Invoke(this, $"Restore failed: {ex.Message}");
            }
        }
    }

    private async void ExportHistory_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedFileName = $"ClipVault-Export-{DateTime.Now:yyyyMMdd}"
        };
        picker.FileTypeChoices.Add("ClipVault Export JSON", new[] { ".json" });
        InitializeWithWindow.Initialize(picker, App.CurrentApp.MainWin!.Hwnd);

        var file = await picker.PickSaveFileAsync();
        if (file == null) return;

        try
        {
            await App.CurrentApp.Storage.ExportAsync(
                file.Path,
                App.CurrentApp.HistoryStore.Items.ToList(),
                App.CurrentApp.Snippets.Snippets.ToList());
            StatusMessageRequested?.Invoke(this, $"Exported history & snippets to {file.Name}");
        }
        catch (Exception ex)
        {
            StatusMessageRequested?.Invoke(this, $"Export failed: {ex.Message}");
        }
    }

    private async void ImportHistory_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".json");
        InitializeWithWindow.Initialize(picker, App.CurrentApp.MainWin!.Hwnd);

        var file = await picker.PickSingleFileAsync();
        if (file == null) return;

        try
        {
            var result = await App.CurrentApp.Storage.ImportAsync(
                file.Path,
                App.CurrentApp.HistoryStore.Items.ToList(),
                App.CurrentApp.Snippets.Snippets.ToList());

            await App.CurrentApp.HistoryStore.ReplaceAllAsync(result.MergedHistory);
            await App.CurrentApp.Snippets.ReplaceAllAsync(result.MergedSnippets);
            RefreshStorageStats();
            StatusMessageRequested?.Invoke(this, $"Imported {result.ImportedHistoryCount} history items and {result.ImportedSnippetCount} snippets.");
        }
        catch (Exception ex)
        {
            StatusMessageRequested?.Invoke(this, $"Import failed: {ex.Message}");
        }
    }

    private async void ClearUnpinned_Click(object sender, RoutedEventArgs e)
    {
        var confirm = new ContentDialog
        {
            Title = "Clear unpinned history?",
            Content = "This permanently deletes all unpinned clipboard items and their local image files. Pinned items will be kept.",
            PrimaryButtonText = "Clear Unpinned",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() == ContentDialogResult.Primary)
        {
            await App.CurrentApp.HistoryStore.ClearUnpinnedAsync();
            RefreshStorageStats();
            StatusMessageRequested?.Invoke(this, "Cleared all unpinned history.");
        }
    }

    private async void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        var confirm = new ContentDialog
        {
            Title = "Clear ALL clipboard history?",
            Content = "Warning: This permanently deletes ALL clipboard history, including pinned items and saved images. Snippets will not be deleted.",
            PrimaryButtonText = "Delete Everything",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() == ContentDialogResult.Primary)
        {
            await App.CurrentApp.HistoryStore.ClearAllAsync();
            RefreshStorageStats();
            StatusMessageRequested?.Invoke(this, "Cleared all clipboard history.");
        }
    }

    private async void ClearRecentSensitive_Click(object sender, RoutedEventArgs e)
    {
        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-15);
        var recentIds = App.CurrentApp.HistoryStore.Items
            .Where(i => i.CreatedAtUtc >= cutoff)
            .Select(i => i.Id)
            .ToList();

        if (recentIds.Count == 0)
        {
            StatusMessageRequested?.Invoke(this, "No clipboard items were captured in the last 15 minutes.");
            return;
        }

        var confirm = new ContentDialog
        {
            Title = "Clear recent items?",
            Content = $"Remove {recentIds.Count} item(s) captured in the last 15 minutes?",
            PrimaryButtonText = "Clear Recent",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() == ContentDialogResult.Primary)
        {
            await App.CurrentApp.HistoryStore.DeleteItemsAsync(recentIds);
            RefreshStorageStats();
            StatusMessageRequested?.Invoke(this, $"Removed {recentIds.Count} recent item(s).");
        }
    }
}
