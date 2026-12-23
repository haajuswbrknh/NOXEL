// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using System.Reflection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Noxel.App.Animations;
using Noxel.App.Infrastructure;
using Noxel.App.Services;
using Noxel.App.Views;
using Noxel.Core.Infrastructure;

namespace Noxel.App;

public sealed partial class MainWindow : Window
{
    private readonly bool _intro;
    private bool _ready, _splashDone;
    /// <summary>Set when NOXEL releases the window to the tray (close without exiting).</summary>
    public bool ReleaseToTray { get; set; }
    private string _pendingPage = "Dashboard";
    private NoxelController? C => App.Controller;

    public MainWindow(bool playIntro)
    {
        InitializeComponent();
        _intro = playIntro;
        Title = "NOXEL";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        WindowHelper.SetIcon(this);
        VersionText.Text = "v" + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0");

        var settings = App.Settings;
        // Narrow layouts are supported down to this size; below it the UI would stop being usable.
        WindowHelper.SetMinSize(this, 420, 520);
        WindowHelper.RestorePlacement(this, settings.MainPlacement, 1220, 800);
        if (settings.MainPlacement.Maximized && AppWindow.Presenter is OverlappedPresenter op) op.Maximize();
        ApplyTheme();

        Root.SizeChanged += (_, e) => UpdateTitleBar(e.NewSize.Width);
        NavList.SizeChanged += (_, _) => MovePill(animate: false);
        Pinned.SizeChanged += (_, _) => MoveEdgeMarker(animate: false);
        // After the sidebar changes shape, the pill and edge marker move once the new layout is in (not before it,
        // where they'd land on the old positions and then jump).
        SidebarGrid.LayoutUpdated += (_, _) =>
        {
            if (!_pillPending) return;
            _pillPending = false;
            MovePill(animate: false);
        };
        Motion.Throb(StatusHalo, false);   // no glow until the status is known
        FooterRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        FooterRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        FooterRow.RowSpacing = 2;
        VisibilityChanged += (_, e) => { _visible = e.Visible; UpdateBackdropMotion(); };
        AppWindow.Closing += OnClosing;
        AppWindow.Changed += OnWindowChanged;

        if (_intro)
        {
            Shell.Opacity = 0;
            Splash.Visibility = Visibility.Visible;
            // Keep the window off-screen (cloaked) until the intro's first frame is composed, so neither the
            // translucent backdrop nor an empty frame shows before the darkness. A timer guarantees it appears.
            WindowHelper.SetCloaked(this, true);
            Splash.Started += OnSplashStarted;
            var reveal = DispatcherQueue.CreateTimer();
            reveal.Interval = TimeSpan.FromSeconds(1.5);
            reveal.IsRepeating = false;
            reveal.Tick += (_, _) => Uncloak();
            reveal.Start();
            Splash.Finished += OnSplashFinished;
            Splash.HandoffStarting += OnSplashHandoff;
            // The intro's mark lands on the sidebar's mark while the interface fades in under it.
            Splash.HandoffTarget = () =>
            {
                if (BrandMark.ActualWidth <= 0) return null;
                var p = BrandMark.TransformToVisual(Splash).TransformPoint(new global::Windows.Foundation.Point(BrandMark.ActualWidth / 2, BrandMark.ActualHeight / 2));
                return new global::Windows.Foundation.Rect(p.X - BrandMark.ActualWidth / 2, p.Y - BrandMark.ActualHeight / 2, BrandMark.ActualWidth, BrandMark.ActualHeight);
            };
        }
        else
        {
            _splashDone = true;
            // Opening from the tray / compact view: a short fade-rise instead of popping in.
            Root.Loaded += (_, _) => { Motion.WindowContentEnter(Shell); Motion.ShellEnter(Sidebar, ContentHost); };
        }
    }

    public void ApplyTheme()
    {
        ThemeService.ApplyToWindow(this, Root, App.Settings);
        ApplyBackdrop();
        if (_ready) UpdateStatus();   // animation settings may have changed: the status light follows them
    }

    /// <summary>
    /// The sidebar is full (icons, labels, groups, cards) or a slim icon strip: the strip when the user collapsed it
    /// (button or Ctrl+B, remembered) and always on windows narrower than 1000 px. The strip never opens on hover and
    /// shows no names (owner's call, Dec 20); maximizing or going full screen brings back the full sidebar. The title
    /// bar's status chip gives way before it could ever touch the caption buttons.
    /// </summary>
    private void UpdateTitleBar(double width)
    {
        bool narrow = width < Responsive.SidebarFullMin;
        bool big = IsMaximizedOrFullScreen();
        if (big && !_big && App.Settings.SidebarCollapsed)
        {
            // Maximized or full screen: the full sidebar comes back (it can still be collapsed again afterwards).
            _big = big;
            _narrow = narrow;
            SetCollapsed(false);
        }
        _big = big;
        if (narrow != _narrow || Sidebar.Tag is null)
        {
            _narrow = narrow;
            Sidebar.Tag = "set";
            LayoutSidebar(animate: false);
        }
        TitleStatus.Visibility = width >= 640 ? Visibility.Visible : Visibility.Collapsed;
        VersionBadge.Visibility = width >= 470 ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool _narrow, _big;

    private bool IsMaximizedOrFullScreen() =>
        AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen
        || AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized };
    private const double SidebarFull = 220, SidebarSlim = 64;

    private bool Collapsed => _narrow || App.Settings.SidebarCollapsed;
    private bool SidebarOpen => !Collapsed;

    /// <summary>Lays the sidebar out for its state. <paramref name="animate"/>: its contents slide and fade in.</summary>
    private void LayoutSidebar(bool animate)
    {
        bool open = SidebarOpen;
        double pinned = Collapsed ? SidebarSlim : SidebarFull;
        SidebarCol.Width = new GridLength(pinned + 10);
        TitleLeftInset.Width = new GridLength(pinned + 10);
        Sidebar.Width = open ? SidebarFull : SidebarSlim;
        SidebarGrid.Margin = open ? new Thickness(10, 0, 10, 8) : new Thickness(8, 0, 8, 8);
        BrandText.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Brand.Padding = open ? new Thickness(5, 0, 0, 0) : new Thickness(7, 0, 0, 0);
        foreach (var b in LabelledButtons()) SetLabelVisible(b, open);
        foreach (var t in NavList.Children.OfType<TextBlock>()) t.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        TelegramCard.Visibility = open && TelegramWanted ? Visibility.Visible : Visibility.Collapsed;

        // Footer: compact view and the collapse switch side by side in the full sidebar, stacked in the strip. A narrow
        // window always keeps the strip, so the switch is hidden there.
        Grid.SetColumn(CollapseButton, Collapsed ? 0 : 1);
        Grid.SetRow(CollapseButton, Collapsed ? 1 : 0);
        CollapseButton.Width = Collapsed ? SidebarSlim - 18 : 40;
        CollapseButton.Visibility = _narrow ? Visibility.Collapsed : Visibility.Visible;
        CollapseButton.HorizontalAlignment = HorizontalAlignment.Left;
        CollapseIcon.Glyph = Collapsed ? "\uE76C" : "\uE76B";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(CollapseButton,
            App.Settings.SidebarCollapsed ? "Expand the sidebar" : "Collapse the sidebar");

        UpdateBadges();
        // Only what was hidden fades in (labels, group names, cards); the icons stay exactly where they were.
        if (animate && open) foreach (var e in SidebarExtras()) Motion.FadeIn(e);
        _pillPending = true;   // the pill and edge marker move once the new layout is measured (see the constructor)
    }

    /// <summary>The parts that show only in the open sidebar.</summary>
    private IEnumerable<UIElement> SidebarExtras()
    {
        foreach (var b in LabelledButtons())
            if (b.Content is StackPanel sp && sp.Children.Count > 1) yield return sp.Children[1];
        foreach (var t in NavList.Children.OfType<TextBlock>()) yield return t;
        yield return BrandText;
        if (TelegramCard.Visibility == Visibility.Visible) yield return TelegramCard;
    }

    private bool _pillPending;

    private static void SetLabelVisible(Button b, bool visible)
    {
        if (b.Content is StackPanel sp && sp.Children.Count > 1) sp.Children[1].Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        b.HorizontalContentAlignment = visible ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        b.Padding = visible ? new Thickness(13, 0, 12, 0) : new Thickness(0);
    }

    /// <summary>Buttons whose label hides in the strip (the collapse switch is icon-only).</summary>
    private IEnumerable<Button> LabelledButtons() => NavList.Children.OfType<Button>().Concat(PinnedButtons()).Append(CompactButton);
    private IEnumerable<Button> PinnedButtons() => Pinned.Children.OfType<Button>();

    private void SetCollapsed(bool collapsed)
    {
        App.Settings.SidebarCollapsed = collapsed;
        C?.SaveSoon();
        LayoutSidebar(animate: true);
    }

    private void OnCollapseClick(object sender, RoutedEventArgs e) => ToggleSidebar();

    private void OnToggleSidebarAccelerator(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ToggleSidebar();
    }

    private void ToggleSidebar()
    {
        if (_narrow) return;   // a narrow window keeps the strip (its switch is hidden there)
        SetCollapsed(!App.Settings.SidebarCollapsed);
    }

    // ------------------------------------------------------------ sidebar content

    private static string CurrentVersion => UpdateService.CurrentVersion().ToString();
    private bool TelegramWanted => App.Settings.CommunityCardVisible(CurrentVersion);

    /// <summary>Badges: "New" on a page with something new until it's opened once; the number of game profiles.</summary>
    private void UpdateBadges()
    {
        bool open = SidebarOpen;
        ColorNewBadge.Visibility = open && !App.Settings.SeenNewBadges.Contains(NewBadgeColor) ? Visibility.Visible : Visibility.Collapsed;
        int games = C?.Games.Profiles.Count ?? 0;
        GamesBadgeText.Text = games.ToString(System.Globalization.CultureInfo.CurrentCulture);
        GamesBadge.Visibility = open && games > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private const string NewBadgeColor = "preview-picture";

    private void MarkBadgeSeen(string key)
    {
        if (App.Settings.SeenNewBadges.Contains(key)) return;
        App.Settings.SeenNewBadges.Add(key);
        C?.SaveSoon();
        UpdateBadges();
    }

    /// <summary>Called by Settings when the Telegram card switch changes.</summary>
    public void RefreshSidebar() => LayoutSidebar(animate: false);

    private void OnTelegramOpen(object sender, RoutedEventArgs e) => CommunityLink.OpenTelegram();

    private void OnTelegramClose(object sender, RoutedEventArgs e)
    {
        App.Settings.CommunityCardDismissedVersion = CurrentVersion;
        C?.SaveSoon();
        Motion.Disappear(TelegramCard, () =>
        {
            TelegramCard.Visibility = Visibility.Collapsed;
            Motion.ResetVisual(TelegramCard);
        });
    }

    /// <summary>The always-available panic button: every color effect off (display modes are left alone).</summary>
    private void RestoreOriginalColors()
    {
        var c = C;
        if (c is null) return;
        if (!c.ColorEnabled)
        {
            c.Raise("Colors are already original", "No color effects are on.", NoticeKind.Info);
            return;
        }
        c.SetColorEnabled(false);
        c.Raise("Original colors restored", "All color effects are off. Turn the look back on from Color Studio or a preset.", NoticeKind.Success);
    }


    private void OnFrameNavigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        if (e.Content is FrameworkElement page) Motion.PageEnter(page, MotionLayer);
    }

    // ------------------------------------------------------------ lifecycle

    public void OnBackendReady()
    {
        _ready = true;
        LoadingRing.IsActive = false;
        LoadingRing.Visibility = Visibility.Collapsed;
        var c = C!;
        c.NoticeRaised += ShowNotice;
        c.NoticeDismissed += NoticeHost.Dismiss;
        c.ColorChanged += UpdateStatus;
        c.MonitorsChanged += UpdateStatus;
        c.PresetsChanged += UpdateStatus;
        void OnSystemTheme() => DispatcherQueue.TryEnqueue(UpdateStatus);
        ThemeService.SystemThemeChanged += OnSystemTheme;
        void OnGame() => DispatcherQueue.TryEnqueue(UpdateBackdropMotion);
        c.GameChanged += OnGame;
        Closed += (_, _) =>
        {
            ThemeService.SystemThemeChanged -= OnSystemTheme;
            c.GameChanged -= OnGame;
            c.NoticeRaised -= ShowNotice;
            c.NoticeDismissed -= NoticeHost.Dismiss;
            c.ColorChanged -= UpdateStatus;
            c.MonitorsChanged -= UpdateStatus;
            c.PresetsChanged -= UpdateStatus;
        };
        UpdateStatus();
        NavigateTo(_pendingPage);
        if (_intro && !_splashDone) Splash.BackendReady();
    }

    private bool _uncloaked;

    private void Uncloak()
    {
        if (_uncloaked) return;
        _uncloaked = true;
        WindowHelper.SetCloaked(this, false);
    }

    /// <summary>The intro's first frame is composed (dark, timeline running): show the window.</summary>
    private void OnSplashStarted(object? sender, EventArgs e)
    {
        Splash.Started -= OnSplashStarted;
        Uncloak();
    }

    /// <summary>The intro is handing over: fade the real, already loaded interface in underneath it.</summary>
    private void OnSplashHandoff(object? sender, EventArgs e)
    {
        var sb = new Storyboard();
        var a = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(620), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
        Storyboard.SetTarget(a, Shell);
        Storyboard.SetTargetProperty(a, "Opacity");
        sb.Children.Add(a);
        sb.Begin();
        // The sidebar slides in from the left and the page rises into place, a beat apart.
        Motion.ShellEnter(Sidebar, ContentHost);
    }

    private void OnSplashFinished(object? sender, EventArgs e)
    {
        _splashDone = true;
        Uncloak();
        Splash.Started -= OnSplashStarted;
        Splash.HandoffStarting -= OnSplashHandoff;
        Splash.HandoffTarget = null;
        Shell.Opacity = 1;
        Root.Children.Remove(Splash); // release all intro resources
    }

    public void ShowFatal(Exception ex)
    {
        Uncloak();
        Splash.Visibility = Visibility.Collapsed;
        Shell.Opacity = 1;
        FatalPanel.Visibility = Visibility.Visible;
        FatalText.Text = ex.Message;
        FatalPath.Text = "Details were written to " + Path.Combine(AppPaths.Logs, "crash.log");
    }

    private void OnOpenLogs(object sender, RoutedEventArgs e) => App.OpenFolder(AppPaths.Logs);
    private void OnFatalExit(object sender, RoutedEventArgs e) => App.Current.ExitApp();

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        WindowHelper.SavePlacement(this, App.Settings.MainPlacement);
        if (App.IsExiting || ReleaseToTray) return;
        if (App.Settings.CloseToTray && _ready)
        {
            // Let the close happen: the window is released and NOXEL keeps running in the tray.
            App.Current.OnMainReleased(this);
            if (!App.Settings.TrayHintShown)
            {
                App.Settings.TrayHintShown = true;
                C?.SaveSoon();
                C?.Host.ShowBalloon("NOXEL is still running", "Your look and hotkeys stay active. Right-click the tray icon to exit.");
            }
            return;
        }
        args.Cancel = true;
        App.Current.ExitApp();
    }

    private void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (_ready && (args.DidSizeChange || args.DidPositionChange || args.DidPresenterChange))
        {
            WindowHelper.SavePlacement(this, App.Settings.MainPlacement);
            C?.SaveSoon();
        }
        if (args.DidPresenterChange || args.DidSizeChange)
        {
            if (App.Settings.MinimizeToTray && _ready && sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
                App.Current.HideMain();
        }
    }

    // ------------------------------------------------------------ navigation

    public void NavigateTo(string tag)
    {
        _pendingPage = tag;
        if (!_ready) return;
        Type page = tag switch
        {
            "Display" => typeof(DisplayPage),
            "Color" => typeof(ColorStudioPage),
            "Presets" => typeof(PresetsPage),
            "Games" => typeof(GamesPage),
            "Monitors" => typeof(MonitorControlPage),
            "Settings" => typeof(SettingsPage),
            "Updates" => typeof(UpdatesPage),
            _ => typeof(DashboardPage),
        };
        if (ContentFrame.CurrentSourcePageType == page)
        {
            // Back on the current page before a pending switch happened: cancel that switch.
            if (_navTarget is not null) { _navGen++; _navTarget = null; ClearShot(ExitShot); }
        }
        else if (_navTarget != page) SwapPage(page);
        Select(tag);
        UpdateBackdropMotion();
        if (tag == "Color") MarkBadgeSeen(NewBadgeColor);
    }


    // ------------------------------------------------------------ background

    private bool _visible = true;

    /// <summary>Classic glows, or the user's own picture or GIF (any theme). High contrast is always classic.</summary>
    public void ApplyBackdrop()
    {
        var s = App.Settings;
        bool picture = !ThemeService.HighContrast && s.Backdrop == "Custom" && s.BackdropImage is not null && File.Exists(s.BackdropImage);
        try
        {
            if (picture) Picture.Apply(s.BackdropImage, s.BackdropImageOpacity);
        }
        catch (Exception ex)
        {
            Log.Warn($"Background picture couldn't be shown: {ex.Message}");
            picture = false;   // the classic background is always safe
        }
        Log.Info($"Background: {(picture ? "your picture" : "Classic")} (setting {s.Backdrop}, high contrast {ThemeService.HighContrast})");
        Picture.Visibility = picture ? Visibility.Visible : Visibility.Collapsed;
        ClassicBackdrop.Visibility = picture ? Visibility.Collapsed : Visibility.Visible;
        UpdateBackdropMotion();
    }

    /// <summary>
    /// A GIF background plays only when it can't get in the way: it holds still with animations off or reduced motion,
    /// while a game profile is active, while the window is hidden, and in Color Studio (where it also dims, so it doesn't
    /// sway how colors look).
    /// </summary>
    private void UpdateBackdropMotion()
    {
        if (Picture.Visibility != Visibility.Visible) { Picture.SetMoving(false); return; }
        bool color = _selectedTag == "Color";
        Picture.SetDimmed(color);
        Picture.SetMoving(Motion.Enabled && _visible && !color && C?.ActiveGame is null);
    }

    // ------------------------------------------------------------ sidebar

    private string _selectedTag = "";

    /// <summary>Marks the page's sidebar item and glides the pill to it (pinned items get their own highlight).</summary>
    private void Select(string tag)
    {
        if (_selectedTag == tag) return;
        bool first = _selectedTag.Length == 0;
        _selectedTag = tag;
        foreach (var b in NavList.Children.OfType<Button>()) Mark(b, (string)b.Tag == tag, pinned: false);
        foreach (var b in PinnedButtons()) Mark(b, (string)b.Tag == tag, pinned: true);
        MovePill(animate: !first);
    }

    private static void Mark(Button b, bool on, bool pinned)
    {
        var style = (Style)Application.Current.Resources[on ? (pinned ? "NavItemButtonPinnedSelected" : "NavItemButtonSelected") : "NavItemButton"];
        if (!ReferenceEquals(b.Style, style)) b.Style = style;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(b, on ? "Current page" : "");
    }

    private void MovePill(bool animate)
    {
        var item = NavList.Children.OfType<Button>().FirstOrDefault(b => (string)b.Tag == _selectedTag);
        if (item is null || item.ActualHeight <= 0) NavPill.Opacity = 0;
        else
        {
            var y = (float)item.TransformToVisual(NavList).TransformPoint(default).Y;
            NavPill.Opacity = 1;
            Motion.Glide(NavPill, y, animate);
        }
        MoveEdgeMarker(animate);
    }

    /// <summary>The edge marker follows the selected item, pinned ones included, in the open sidebar and the strip.</summary>
    private void MoveEdgeMarker(bool animate)
    {
        var item = NavList.Children.OfType<Button>().Concat(PinnedButtons()).FirstOrDefault(b => (string)b.Tag == _selectedTag);
        var host = EdgeMarker.Parent as FrameworkElement;
        if (item is null || host is null || item.ActualHeight <= 0 || item.Visibility != Visibility.Visible) { EdgeMarker.Opacity = 0; return; }
        var top = item.TransformToVisual(host).TransformPoint(default).Y;
        // Hidden while the item is scrolled out of the list's view.
        var view = NavScroll.TransformToVisual(host).TransformPoint(default).Y;
        bool inList = NavList.Children.Contains(item);
        bool visible = !inList || (top + item.ActualHeight / 2 >= view && top + item.ActualHeight / 2 <= view + NavScroll.ActualHeight);
        EdgeMarker.Opacity = visible ? 1 : 0;
        Motion.Glide(EdgeMarker, (float)(top + (item.ActualHeight - EdgeMarker.Height) / 2), animate);
    }

    private void OnNavScrolled(object? sender, ScrollViewerViewChangedEventArgs e) => MoveEdgeMarker(animate: false);

    private void OnNavItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        if (tag == "Compact") App.Current.ShowCompact();
        else if (tag == "Restore") RestoreOriginalColors();
        else NavigateTo(tag);
    }

    /// <summary>Up/Down move between sidebar items, as in a list.</summary>
    private void OnNavKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key is not (global::Windows.System.VirtualKey.Down or global::Windows.System.VirtualKey.Up)) return;
        var items = NavList.Children.OfType<Button>().ToList();
        int i = items.FindIndex(b => b.FocusState != FocusState.Unfocused);
        if (i < 0) return;
        int next = Math.Clamp(i + (e.Key == global::Windows.System.VirtualKey.Down ? 1 : -1), 0, items.Count - 1);
        items[next].Focus(FocusState.Keyboard);
        e.Handled = true;
    }

    private int _navGen;
    private Type? _navTarget;

    /// <summary>
    /// Page change: a still of the current page is taken (stays on the GPU, no pixel read-back), the Frame switches
    /// to the cached page, and the still fades out underneath while the new page fades and rises in. Rapid clicks
    /// only ever honour the latest target; a still from an earlier click is dropped at once.
    /// NOXEL animates this itself (not Frame transitions) so it follows NOXEL's animation settings.
    /// </summary>
    private async void SwapPage(Type page)
    {
        int gen = ++_navGen;
        _navTarget = page;
        ClearShot(ExitShot);
        if (Motion.Enabled && ContentFrame.Content is FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 })
        {
            try
            {
                var shot = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
                await shot.RenderAsync(ContentFrame);
                if (gen != _navGen) return;
                ExitShot.Source = shot;
                ExitShot.Width = ContentFrame.ActualWidth;
                ExitShot.Height = ContentFrame.ActualHeight;
                ExitShot.Opacity = 1;
                ExitShot.Visibility = Visibility.Visible;
            }
            catch { ClearShot(ExitShot); } // a still is decoration only
        }
        if (gen != _navGen) return;
        _navTarget = null;
        // The page being left goes back to the top (while it's still in the window; the still above hides the jump),
        // so every page opens at its top when you come back to it (owner's call, Dec 20).
        if ((ContentFrame.Content as FrameworkElement)?.FindName("PageScroll") is ScrollView leftScroll) SmoothScroll.ToTop(leftScroll);
        ContentFrame.Navigate(page, null, new SuppressNavigationTransitionInfo());
        if (ExitShot.Visibility == Visibility.Visible)
            Motion.FadeAway(ExitShot, Motion.PageExit, () => { if (gen == _navGen) ClearShot(ExitShot); });
    }

    private static void ClearShot(Image shot)
    {
        shot.Source = null;
        shot.Visibility = Visibility.Collapsed;
    }

    private int _themeGen;

    /// <summary>Theme or material change: the old look fades out over the new one instead of switching in one frame.</summary>
    public async void ApplyThemeAnimated()
    {
        int gen = ++_themeGen;
        if (Motion.Enabled && _splashDone && Root.ActualWidth > 0 && AppWindow.IsVisible)
        {
            try
            {
                var shot = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
                await shot.RenderAsync(Shell);
                if (gen != _themeGen) return;
                ThemeShot.Source = shot;
                ThemeShot.Width = Shell.ActualWidth;
                ThemeShot.Height = Shell.ActualHeight;
                ThemeShot.Visibility = Visibility.Visible;
            }
            catch { ClearShot(ThemeShot); }
        }
        if (gen != _themeGen) return;
        ApplyTheme();
        if (ThemeShot.Visibility == Visibility.Visible)
            Motion.FadeAway(ThemeShot, Motion.Theme, () => { if (gen == _themeGen) ClearShot(ThemeShot); });
    }


    // ------------------------------------------------------------ status & notices

    private void UpdateStatus()
    {
        var c = C;
        if (c is null) return;
        bool on = c.ColorEnabled;
        StatusDot.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        StatusDotOff.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        Motion.Throb(StatusHalo, on);
        UpdateBadges();
        var m = c.SelectedMonitor;
        StatusText.Text = $"{(on ? "Look on" : "Look off")} · {c.ActivePresetLabel}" + (m is null ? "" : $" · {m.Current.Width}×{m.Current.Height} @ {m.CurrentRefreshText}");
    }

    private void ShowNotice(Notice n) => NoticeHost.Show(n);
}
