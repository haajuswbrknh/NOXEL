// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

namespace Noxel.App.Services;

/// <summary>Requests from the tray panel, which draws the tray menu in NOXEL's own look.</summary>
public sealed partial class NoxelController
{
    /// <summary>The tray icon was right-clicked: show the tray panel at this point (physical pixels).</summary>
    public event Action<int, int>? TrayPanelRequested;

    public void RequestWindow(WindowRequest r) => WindowRequested?.Invoke(r);
    public void RequestExit() => ExitRequested?.Invoke();

    /// <summary>Opens the plain Windows tray menu (used when the tray panel can't be shown).</summary>
    public void ShowClassicTrayMenu() => Host?.ShowClassicTrayMenu();

    private void OnTrayMenuRequested(int x, int y)
    {
        if (TrayPanelRequested is null) { ShowClassicTrayMenu(); return; }
        TrayPanelRequested.Invoke(x, y);
    }
}
