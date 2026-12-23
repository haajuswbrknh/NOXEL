// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Noxel.App.Infrastructure;
using Noxel.App.Services;
using Noxel.Core.Games;
using Noxel.Core.Presets;
using Windows.Storage.Pickers;

namespace Noxel.App.Views;

/// <summary>
/// Game profiles: when a game comes to the front, NOXEL turns on the preset picked for it. Its own sidebar page since
/// Dec 2026 (it was a card on Presets).
/// </summary>
public sealed partial class GamesPage : Page
{
    private readonly NoxelController _c = App.Controller!;

    public GamesPage()
    {
        InitializeComponent();
        NavigationCacheMode = Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Enabled;
        SmoothScroll.Attach(PageScroll);
        Loaded += (_, _) =>
        {
            _c.GameChanged += OnGameChanged;
            _c.PresetsChanged += OnGameChanged;   // a renamed or deleted preset shows in the rows' pickers
            RefreshGames();
        };
        Unloaded += (_, _) =>
        {
            _c.GameChanged -= OnGameChanged;
            _c.PresetsChanged -= OnGameChanged;
        };
    }

    private bool _gamesUpdating, _gamesRowEdit;

    /// <summary>
    /// Saves an edit made inside a row (name, preset, on/off) without rebuilding the rows: a rebuild on the name box
    /// losing focus removed the control being clicked, so that click did nothing.
    /// </summary>
    private void SaveRowEdit()
    {
        _gamesRowEdit = true;
        try { _c.SaveGameProfiles(); }
        finally { _gamesRowEdit = false; }
    }

    private void OnGameChanged() => RefreshGames();

    private void RefreshGames()
    {
        _gamesUpdating = true;
        try
        {
            var g = _c.Games;
            GamesSwitch.IsOn = g.Enabled;
            GamesRestore.IsChecked = g.RestoreWhenClosed;
            GamesRestore.IsEnabled = g.Enabled;
            if (!_gamesRowEdit)
            {
                GamesList.Children.Clear();
                var presets = _c.Presets.All.ToList();
                foreach (var p in g.Profiles) GamesList.Children.Add(GameRow(p, presets));
            }
            GamesEmpty.Visibility = g.Profiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (_c.SafeMode && g.Profiles.Count > 0)
                ShowGamesStatus("Game profiles are paused while NOXEL runs in safe mode.");
            else if (_c.ActiveGame is { } active)
                ShowGamesStatus($"{active.Name} is running, so its preset is on.");
            else if (g.Enabled && g.Profiles.Any(p => p.Enabled) && !_c.GameWatcherRunning)
                ShowGamesStatus("Windows didn't let NOXEL watch for games right now. Try turning game profiles off and on.");
            else GamesStatus.Visibility = Visibility.Collapsed;
        }
        finally { _gamesUpdating = false; }
    }

    private void ShowGamesStatus(string text)
    {
        GamesStatus.Text = text;
        GamesStatus.Visibility = Visibility.Visible;
    }

    private FrameworkElement GameRow(GameProfile profile, List<Preset> presets)
    {
        var grid = new Grid { ColumnSpacing = 10, Padding = new Thickness(12, 8, 8, 8), CornerRadius = new CornerRadius(8),
            Background = (Brush)Application.Current.Resources.ThemeDictionariesLookup("NoxelGlassFillSubtle") };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 140 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // The game's own icon from its .exe on this PC (no logos ship with NOXEL); a controller glyph until then.
        var iconHost = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(9), VerticalAlignment = VerticalAlignment.Center,
            Background = (Brush)Application.Current.Resources.ThemeDictionariesLookup("NoxelAccentSoft"),
            Child = new FontIcon { Glyph = "\uE7FC", FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        grid.Children.Add(iconHost);
        _ = LoadGameIconAsync(profile, iconHost);

        var names = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var nameBox = new TextBox { Text = profile.Name, MaxLength = 64, MinWidth = 120 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(nameBox, "Game name");
        nameBox.LostFocus += (_, _) =>
        {
            var n = nameBox.Text.Trim();
            if (n.Length == 0 || n == profile.Name) { nameBox.Text = profile.Name; return; }
            profile.Name = n;
            SaveRowEdit();
        };
        names.Children.Add(nameBox);
        names.Children.Add(new TextBlock { Text = profile.Process + ".exe", Style = (Style)Application.Current.Resources["FaintText"],
            FontFamily = (FontFamily)Application.Current.Resources["NoxelMono"], TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(names, 1);
        grid.Children.Add(names);

        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center, PlaceholderText = "Choose a preset" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, $"Preset for {profile.Name}");
        box.ItemsSource = presets.Select(p => p.Name).ToList();
        box.SelectedIndex = presets.FindIndex(p => p.Id == profile.PresetId);
        box.SelectionChanged += (_, _) =>
        {
            if (_gamesUpdating || box.SelectedIndex < 0) return;
            profile.PresetId = presets[box.SelectedIndex].Id;
            SaveRowEdit();
        };
        Grid.SetColumn(box, 2);
        grid.Children.Add(box);

        var on = new ToggleSwitch { IsOn = profile.Enabled, OnContent = "", OffContent = "", MinWidth = 0, Width = 44, VerticalAlignment = VerticalAlignment.Center };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(on, $"Use the profile for {profile.Name}");
        ToolTipService.SetToolTip(on, "Use this profile");
        on.Toggled += (_, _) =>
        {
            if (_gamesUpdating) return;
            profile.Enabled = on.IsOn;
            SaveRowEdit();
        };
        Grid.SetColumn(on, 3);
        grid.Children.Add(on);

        var remove = new Button { Content = new FontIcon { Glyph = "", FontSize = 14 }, Padding = new Thickness(8), VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(remove, $"Remove {profile.Name}");
        ToolTipService.SetToolTip(remove, "Remove");
        remove.Click += (_, _) =>
        {
            _c.Games.Profiles.RemoveAll(p => p.Id == profile.Id);
            _c.SaveGameProfiles();
            RefreshGames();
        };
        Grid.SetColumn(remove, 4);
        grid.Children.Add(remove);
        return grid;
    }

    private void OnGamesToggled(object sender, RoutedEventArgs e)
    {
        if (_gamesUpdating) return;
        _c.Games.Enabled = GamesSwitch.IsOn;
        _c.SaveGameProfiles();
        RefreshGames();
    }

    private void OnGamesRestoreChanged(object sender, RoutedEventArgs e)
    {
        if (_gamesUpdating) return;
        _c.Games.RestoreWhenClosed = GamesRestore.IsChecked == true;
        _c.SaveGameProfiles();
    }

    private void OnAddGameMenuOpening(object? sender, object e)
    {
        AddGameMenu.Items.Clear();
        var known = _c.Games.Profiles.Select(p => p.Process).ToHashSet();
        var apps = NoxelController.RunningApps().Where(a => !known.Contains(a.Process)).ToList();
        if (apps.Count == 0)
        {
            AddGameMenu.Items.Add(new MenuFlyoutItem { Text = "No other open programs. Start your game first, or browse for its .exe.", IsEnabled = false });
            return;
        }
        foreach (var (process, title) in apps.Take(30))
        {
            var item = new MenuFlyoutItem { Text = $"{title}  ({process}.exe)" };
            item.Click += (_, _) => AddGame(process, title, ProcessImage.FindExe(process));
            AddGameMenu.Items.Add(item);
        }
    }

    private async void OnBrowseGame(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add(".exe");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WindowHelper.Hwnd(App.Main!));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        AddGame(file.Path, null, file.Path);
    }

    private void AddGame(string exeOrProcess, string? title, string? exePath = null)
    {
        var process = GameProcess.Normalize(exeOrProcess);
        if (process.Length == 0) return;
        if (GameProcess.IsSystem(process)) { _c.Raise("Game profiles", $"{process}.exe is part of Windows or NOXEL, so it can't be a game profile.", NoticeKind.Warning); return; }
        if (_c.Games.Profiles.Any(p => p.Process == process)) { _c.Raise("Game profiles", $"{process}.exe already has a profile.", NoticeKind.Info); return; }
        if (_c.Games.Profiles.Count >= GameProfileSettings.MaxProfiles) { _c.Raise("Game profiles", "That's the most game profiles NOXEL keeps. Remove one first.", NoticeKind.Warning); return; }
        // Start with the preset you have on now, or the Competitive built-in; you can change it right away.
        var preset = _c.ActivePreset ?? _c.Presets.Find(BuiltInPresets.CompetitiveId) ?? _c.Presets.All.FirstOrDefault();
        if (preset is null) { _c.Raise("Game profiles", "Make a preset first, then add your game.", NoticeKind.Warning); return; }
        var name = title is { Length: > 0 and <= 40 } ? title : GameProcess.FriendlyName(process);
        if (exePath is not null && GameProcess.Normalize(exePath) != process) exePath = null;
        _c.Games.Profiles.Add(new GameProfile { Process = process, Name = name, PresetId = preset.Id, ExePath = exePath });
        _c.SaveGameProfiles();
        RefreshGames();
        _c.Raise(name, $"Added. When {name} comes to the front, \"{preset.Name}\" turns on. You can pick another preset here.", NoticeKind.Success);
    }

    private static async Task LoadGameIconAsync(GameProfile profile, Border host)
    {
        // Profiles from before icons existed have no path: pick it up the next time the game is running here.
        if (profile.ExePath is null && ProcessImage.FindExe(profile.Process) is { } found && GameProcess.Normalize(found) == profile.Process)
            profile.ExePath = found;
        var icon = await ProcessImage.IconAsync(profile.ExePath);
        if (icon is null) return;
        host.Background = null;
        host.Child = new Image { Source = icon, Width = 32, Height = 32, Stretch = Stretch.Uniform };
    }

}
