// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Noxel.App.Animations;
using Noxel.App.Infrastructure;
using Noxel.App.Services;
using Windows.Graphics;

namespace Noxel.App.Views;

/// <summary>
/// The tray icon's right-click menu, drawn in NOXEL's own look (theme, accent, glass) instead of the plain Windows
/// menu. It opens next to the pointer, closes when you click anywhere else or press Esc, and is kept between uses
/// so it opens instantly. The classic Windows menu is still used if this window can't be shown.
/// </summary>
public sealed partial class TrayPanel : Window
{
    private const double WidthDip = 320;
    private readonly NoxelController _c = App.Controller!;
    private bool _updating;
    private PointInt32 _anchor;

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

    public TrayPanel()
    {
        InitializeComponent();
        var p = OverlappedPresenter.Create();
        p.SetBorderAndTitleBar(true, false);
        p.IsResizable = false;
        p.IsMaximizable = false;
        p.IsMinimizable = false;
        p.IsAlwaysOnTop = true;
        AppWindow.SetPresenter(p);
        AppWindow.IsShownInSwitchers = false;
        WindowHelper.SetIcon(this);
        try { int round = 2; DwmSetWindowAttribute(WindowHelper.Hwnd(this), DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)); } catch { }
        ApplyTheme();

        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated) Dismiss();
        };
        Panel.SizeChanged += (_, _) => Place();
        _c.ColorChanged += OnStateChanged;
        _c.PresetsChanged += OnStateChanged;
        _c.MonitorsChanged += OnStateChanged;
        _c.GameChanged += OnStateChanged;
        Closed += (_, _) =>
        {
            _c.ColorChanged -= OnStateChanged;
            _c.PresetsChanged -= OnStateChanged;
            _c.MonitorsChanged -= OnStateChanged;
            _c.GameChanged -= OnStateChanged;
        };
    }

    public void ApplyTheme() => ThemeService.ApplyToWindow(this, Root, App.Settings);

    private void OnStateChanged() { if (AppWindow.IsVisible) Refresh(); }

    /// <summary>Opens the panel next to the pointer (physical pixels), above it when there is room.</summary>
    public void ShowAt(int x, int y)
    {
        _anchor = new PointInt32(x, y);
        Refresh();
        Place();
        AppWindow.Show(true);
        Activate();
        SetForegroundWindow(WindowHelper.Hwnd(this));
        Motion.WindowContentEnter(Panel);
        ColorSwitch.Focus(FocusState.Programmatic);
    }

    public void Dismiss()
    {
        if (AppWindow.IsVisible) AppWindow.Hide();
    }

    private void Place()
    {
        double s = WindowHelper.Scale(this);
        int w = (int)Math.Ceiling(WidthDip * s);
        double content = Panel.ActualHeight > 0 ? Panel.ActualHeight : 380;
        var wa = DisplayArea.GetFromPoint(_anchor, DisplayAreaFallback.Nearest).WorkArea;
        int h = Math.Min((int)Math.Ceiling((content + 2) * s), wa.Height - (int)(16 * s));
        int gap = (int)(8 * s);
        int left = Math.Clamp(_anchor.X - w, wa.X + gap, wa.X + wa.Width - w - gap);
        int top = _anchor.Y - h - gap;
        if (top < wa.Y + gap) top = Math.Min(_anchor.Y + gap, wa.Y + wa.Height - h - gap);
        AppWindow.MoveAndResize(new RectInt32(left, Math.Max(wa.Y + gap, top), w, h));
    }

    private void Refresh()
    {
        _updating = true;
        try
        {
            PresetName.Text = _c.ActivePresetLabel;
            var m = _c.ToggleMonitor;
            ModeText.Text = m is null ? "No display" : $"{m.Current.Width}×{m.Current.Height} · {m.CurrentRefreshText}";
            ColorSwitch.IsOn = _c.ColorEnabled;

            if (_c.ActiveGame is { } game)
            {
                var preset = _c.Presets.Find(game.PresetId)?.Name ?? "its preset";
                GameText.Text = $"{game.Name} is running · {preset}";
                GameLine.Visibility = Visibility.Visible;
            }
            else GameLine.Visibility = Visibility.Collapsed;

            Favorites.Children.Clear();
            var favs = _c.Presets.Favorites.Take(8).ToList();
            foreach (var f in favs) Favorites.Children.Add(FavoriteRow(f.Id, f.Name, f.Id == App.Settings.ActivePresetId));
            NoFavorites.Visibility = favs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            var native = m is null ? null : _c.NativeFor(m);
            var stretched = m is null ? null : _c.StretchedFor(m);
            NativeText.Text = native is { } n ? $"{n.Width}×{n.Height}" : "not found";
            StretchedText.Text = stretched is { } st ? $"{st.Width}×{st.Height}" : "not set";
            NativeButton.IsEnabled = native is not null;
            StretchedButton.IsEnabled = stretched is not null;
            NativeButton.IsChecked = m is not null && native is { } nn && m.Current.SameResolution(nn);
            StretchedButton.IsChecked = m is not null && stretched is { } ss && m.Current.SameResolution(ss);
        }
        finally { _updating = false; }
    }

    private Button FavoriteRow(Guid id, string name, bool active)
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var dot = new Microsoft.UI.Xaml.Shapes.Ellipse
        {
            Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center,
            Fill = (Brush)Application.Current.Resources.ThemeDictionariesLookup(active ? "NoxelAccent" : "NoxelDivider"),
        };
        var text = new TextBlock
        {
            Text = name, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap,
            FontWeight = active ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            Foreground = (Brush)Application.Current.Resources.ThemeDictionariesLookup(active ? "NoxelTextPrimary" : "NoxelTextSecondary"),
        };
        Grid.SetColumn(text, 1);
        grid.Children.Add(dot);
        grid.Children.Add(text);
        var b = new Button
        {
            Content = grid, Tag = id, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = (Brush)Application.Current.Resources.ThemeDictionariesLookup(active ? "NoxelAccentSoft" : "NoxelGlassFillSubtle"),
            BorderThickness = new Thickness(0), Padding = new Thickness(10, 8, 10, 8),
        };
        AutomationPropertiesHelper(b, active ? $"{name}, active" : name);
        b.Click += async (_, _) =>
        {
            Dismiss();
            await _c.ApplyPresetAsync(id);
        };
        return b;
    }

    private static void AutomationPropertiesHelper(DependencyObject o, string name) =>
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(o, name);

    private void OnColorToggled(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        _c.SetColorEnabled(ColorSwitch.IsOn);
    }

    private void OnNative(object sender, RoutedEventArgs e) { Dismiss(); _ = _c.SwitchToNativeAsync(); }
    private void OnStretched(object sender, RoutedEventArgs e) { Dismiss(); _ = _c.SwitchToStretchedAsync(); }
    private void OnOpen(object sender, RoutedEventArgs e) { Dismiss(); _c.RequestWindow(WindowRequest.Main); }
    private void OnCompact(object sender, RoutedEventArgs e) { Dismiss(); _c.RequestWindow(WindowRequest.Compact); }
    private void OnSettings(object sender, RoutedEventArgs e) { Dismiss(); _c.RequestWindow(WindowRequest.Settings); }
    private void OnExit(object sender, RoutedEventArgs e) { Dismiss(); _c.RequestExit(); }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == global::Windows.System.VirtualKey.Escape) { Dismiss(); e.Handled = true; }
    }
}
