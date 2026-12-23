// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Noxel.App.Infrastructure;
using Noxel.Core.Display;
using Windows.Graphics;
using Windows.System;

namespace Noxel.App.Views;

/// <summary>
/// Dead pixel test on one monitor: full screen, one steady color at a time. Click or press → / Space for the next
/// color, ← for the previous one, H to show or hide the help, Esc to close. Nothing changes on its own, so it never flashes.
/// </summary>
public sealed class PixelTestWindow : Window
{
    private readonly UserControl _host;
    private readonly Grid _root;
    private readonly Border _help;
    private readonly TextBlock _title, _tip;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _hideHelp;
    private int _index;

    public PixelTestWindow(MonitorInfo m)
    {
        Title = "NOXEL dead pixel test";
        WindowHelper.SetIcon(this);
        _title = new TextBlock { FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) };
        _tip = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White), Opacity = 0.9 };
        var keys = new TextBlock
        {
            FontSize = 13, TextWrapping = TextWrapping.Wrap, Opacity = 0.75, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
            Text = "Click or press → for the next color, ← to go back, H to hide this, Esc to close.",
        };
        var stack = new StackPanel { Spacing = 6, MaxWidth = 460 };
        stack.Children.Add(_title);
        stack.Children.Add(_tip);
        stack.Children.Add(keys);
        _help = new Border
        {
            Child = stack, Padding = new Thickness(20, 16, 20, 16), CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(global::Windows.UI.Color.FromArgb(0xD0, 0x14, 0x14, 0x18)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        _root = new Grid();
        _root.Children.Add(_help);
        _host = new UserControl { Content = _root, IsTabStop = true, UseSystemFocusVisuals = false };
        _host.KeyDown += OnKeyDown;
        _host.PointerPressed += OnPointerPressed;
        _host.Loaded += (_, _) => _host.Focus(FocusState.Programmatic);
        Content = _host;

        _hideHelp = DispatcherQueue.CreateTimer();
        _hideHelp.Interval = TimeSpan.FromSeconds(5);
        _hideHelp.IsRepeating = false;
        _hideHelp.Tick += (_, _) => _help.Visibility = Visibility.Collapsed;

        var area = DisplayArea.GetFromPoint(new PointInt32(m.PositionX + 8, m.PositionY + 8), DisplayAreaFallback.Nearest);
        AppWindow.Move(new PointInt32(area.OuterBounds.X, area.OuterBounds.Y));
        AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        Show(0);
        _hideHelp.Start();
    }

    private void Show(int index)
    {
        _index = index;
        var c = PixelTest.Colors[index];
        _root.Background = new SolidColorBrush(global::Windows.UI.Color.FromArgb(255, c.R, c.G, c.B));
        _title.Text = $"{c.Name} ({index + 1} of {PixelTest.Colors.Count})";
        _tip.Text = c.Tip;
    }

    private void Step(int step)
    {
        Show(PixelTest.Step(_index, step));
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(_host).Properties;
        Step(p.IsRightButtonPressed ? -1 : 1);
        _host.Focus(FocusState.Programmatic);
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Escape: Close(); break;
            case VirtualKey.Right or VirtualKey.Space or VirtualKey.Enter or VirtualKey.Down or VirtualKey.PageDown: Step(1); break;
            case VirtualKey.Left or VirtualKey.Back or VirtualKey.Up or VirtualKey.PageUp: Step(-1); break;
            case VirtualKey.H:
                _hideHelp.Stop();
                _help.Visibility = _help.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                break;
            default: return;
        }
        e.Handled = true;
    }
}
