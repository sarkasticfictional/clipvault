using ClipVault.Core.Models;
using ClipVault.Core.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ClipVault.App.Views;

public sealed partial class SnippetStudioView : UserControl
{
    public event EventHandler<string>? StatusMessageRequested;

    public SnippetStudioView()
    {
        InitializeComponent();
        App.CurrentApp.Snippets.SnippetsChanged += (_, _) =>
        {
            DispatcherQueue.TryEnqueue(RefreshAll);
        };
        RefreshAll();
    }

    public void RefreshAll()
    {
        var currentCat = CategoryFilterBox.SelectedItem as string ?? "All";
        var categories = App.CurrentApp.Snippets.GetCategories();
        CategoryFilterBox.ItemsSource = categories;
        CategoryFilterBox.SelectedItem = categories.FirstOrDefault(c => c.Equals(currentCat, StringComparison.OrdinalIgnoreCase)) ?? "All";
        RefreshList();
    }

    private void RefreshList()
    {
        var query = SnippetSearchBox.Text;
        var category = CategoryFilterBox.SelectedItem as string;
        bool favOnly = FavoritesOnlyToggle.IsChecked == true;

        var filtered = SearchService.FilterSnippets(App.CurrentApp.Snippets.Snippets, query, category, favOnly);

        SnippetsList.Items.Clear();
        foreach (var snippet in filtered)
        {
            SnippetsList.Items.Add(BuildSnippetCard(snippet));
        }

        EmptyStatePanel.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private UIElement BuildSnippetCard(SnippetItem snippet)
    {
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 12, 14, 12)
        };

        var root = new Grid { RowSpacing = 8 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Top row: Title, badges, action buttons
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = snippet.Title,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 15,
            VerticalAlignment = VerticalAlignment.Center
        });
        titleStack.Children.Add(CreatePill(snippet.Category));
        if (snippet.Shortcut != null && snippet.Shortcut.IsEnabled && snippet.Shortcut.IsValid)
        {
            titleStack.Children.Add(CreatePill(snippet.Shortcut.DisplayText));
        }
        header.Children.Add(titleStack);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var favBtn = CreateIconButton(snippet.IsFavorite ? "\uE735" : "\uE734", snippet.IsFavorite ? "Remove from favorites" : "Add to favorites");
        favBtn.Click += async (_, _) => await App.CurrentApp.Snippets.ToggleFavoriteAsync(snippet.Id);

        var copyBtn = CreateIconButton("\uE8C8", "Copy snippet");
        copyBtn.Click += async (_, _) =>
        {
            await App.CurrentApp.ClipboardWriter.CopyTextAsync(snippet.Content);
            await App.CurrentApp.Snippets.RecordUseAsync(snippet.Id);
            StatusMessageRequested?.Invoke(this, $"Copied snippet \"{snippet.Title}\"");
        };

        var pasteBtn = CreateIconButton("\uE77F", "Paste snippet into previous app");
        pasteBtn.Click += async (_, _) =>
        {
            await App.CurrentApp.Snippets.RecordUseAsync(snippet.Id);
            await App.CurrentApp.ClipboardWriter.PasteTextNowAsync(snippet.Content);
            StatusMessageRequested?.Invoke(this, $"Pasted snippet \"{snippet.Title}\"");
        };

        var editBtn = CreateIconButton("\uE70F", "Edit snippet");
        editBtn.Click += async (_, _) => await ShowSnippetDialogAsync(snippet);

        var delBtn = CreateIconButton("\uE74D", "Delete snippet");
        delBtn.Click += async (_, _) =>
        {
            var confirm = new ContentDialog
            {
                Title = "Delete snippet?",
                Content = $"Are you sure you want to permanently delete \"{snippet.Title}\"?",
                PrimaryButtonText = "Delete",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };
            if (await confirm.ShowAsync() == ContentDialogResult.Primary)
            {
                await App.CurrentApp.Snippets.DeleteAsync(snippet.Id);
                StatusMessageRequested?.Invoke(this, $"Deleted snippet \"{snippet.Title}\"");
            }
        };

        actions.Children.Add(favBtn);
        actions.Children.Add(copyBtn);
        actions.Children.Add(pasteBtn);
        actions.Children.Add(editBtn);
        actions.Children.Add(delBtn);
        Grid.SetColumn(actions, 1);
        header.Children.Add(actions);

        root.Children.Add(header);

        // Content preview
        var contentText = new TextBlock
        {
            Text = snippet.Content,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            MaxLines = 4,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        };
        Grid.SetRow(contentText, 1);
        root.Children.Add(contentText);

        // Footer: tags & usage
        var footer = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (snippet.Tags.Count > 0)
        {
            footer.Children.Add(new TextBlock
            {
                Text = string.Join("  ", snippet.Tags.Select(t => $"#{t}")),
                FontSize = 11,
                Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"]
            });
        }
        footer.Children.Add(new TextBlock
        {
            Text = $"Used {snippet.UseCount} times • Updated {snippet.UpdatedAtUtc.ToLocalTime():MMM d, yyyy}",
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"]
        });
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        card.Child = root;
        return card;
    }

    private static Border CreatePill(string text) => new()
    {
        Background = (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"],
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(7, 2, 7, 2),
        Child = new TextBlock
        {
            Text = text,
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        }
    };

    private static Button CreateIconButton(string glyph, string tooltip)
    {
        var btn = new Button
        {
            Padding = new Thickness(7),
            Height = 30,
            Width = 30,
            Content = new FontIcon { Glyph = glyph, FontSize = 13 }
        };
        ToolTipService.SetToolTip(btn, tooltip);
        return btn;
    }

    public async Task ShowSnippetDialogAsync(SnippetItem? existing = null, string? prefillContent = null, string? prefillTitle = null)
    {
        var titleBox = new TextBox
        {
            Header = "Title",
            PlaceholderText = "e.g., Support Reply Template",
            Text = existing?.Title ?? prefillTitle ?? string.Empty
        };

        var categoryBox = new ComboBox
        {
            Header = "Category",
            IsEditable = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { "General", "Email", "Commands", "Code", "Links", "Addresses" },
            Text = existing?.Category ?? "General"
        };

        var tagsBox = new TextBox
        {
            Header = "Tags (comma-separated)",
            PlaceholderText = "work, git, template",
            Text = existing != null ? string.Join(", ", existing.Tags) : string.Empty
        };

        var contentBox = new TextBox
        {
            Header = "Snippet Content",
            PlaceholderText = "Enter reusable text or code...",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 130,
            MaxHeight = 260,
            Text = existing?.Content ?? prefillContent ?? string.Empty
        };

        var shortcutCombo = new ComboBox
        {
            Header = "Optional Global Shortcut (copies snippet instantly)",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[]
            {
                "None",
                "Ctrl + Alt + 1",
                "Ctrl + Alt + 2",
                "Ctrl + Alt + 3",
                "Ctrl + Alt + 4",
                "Ctrl + Alt + 5",
                "Ctrl + Alt + 6",
                "Ctrl + Alt + 7",
                "Ctrl + Alt + 8",
                "Ctrl + Alt + 9"
            },
            SelectedItem = existing?.Shortcut?.IsEnabled == true ? existing.Shortcut.DisplayText : "None"
        };

        var favCheck = new CheckBox
        {
            Content = "Mark as favorite",
            IsChecked = existing?.IsFavorite ?? false
        };

        var panel = new StackPanel { Spacing = 10, MinWidth = 440 };
        panel.Children.Add(titleBox);
        panel.Children.Add(categoryBox);
        panel.Children.Add(tagsBox);
        panel.Children.Add(contentBox);
        panel.Children.Add(shortcutCombo);
        panel.Children.Add(favCheck);

        var dialog = new ContentDialog
        {
            Title = existing == null ? "New Snippet" : "Edit Snippet",
            Content = new ScrollViewer { Content = panel, MaxHeight = 520 },
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            if (string.IsNullOrWhiteSpace(titleBox.Text) || string.IsNullOrWhiteSpace(contentBox.Text))
            {
                StatusMessageRequested?.Invoke(this, "Snippet title and content are required.");
                return;
            }

            var item = existing ?? new SnippetItem();
            item.Title = titleBox.Text.Trim();
            item.Category = string.IsNullOrWhiteSpace(categoryBox.Text) ? "General" : categoryBox.Text.Trim();
            item.Content = contentBox.Text;
            item.IsFavorite = favCheck.IsChecked == true;
            item.Tags = tagsBox.Text
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var selShortcut = shortcutCombo.SelectedItem as string;
            if (!string.IsNullOrEmpty(selShortcut) && selShortcut.StartsWith("Ctrl + Alt + "))
            {
                char digit = selShortcut[^1];
                item.Shortcut = new ShortcutBinding
                {
                    Modifiers = ShortcutBinding.ModControl | ShortcutBinding.ModAlt,
                    VirtualKey = (uint)digit,
                    DisplayText = selShortcut,
                    IsEnabled = true
                };
            }
            else
            {
                item.Shortcut = null;
            }

            await App.CurrentApp.Snippets.AddOrUpdateAsync(item);
            StatusMessageRequested?.Invoke(this, existing == null ? $"Created snippet \"{item.Title}\"" : $"Updated snippet \"{item.Title}\"");
        }
    }

    private async void NewSnippetButton_Click(object sender, RoutedEventArgs e) => await ShowSnippetDialogAsync();
    private void SnippetSearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshList();
    private void CategoryFilterBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshList();
    private void FavoritesOnlyToggle_Click(object sender, RoutedEventArgs e) => RefreshList();
}
