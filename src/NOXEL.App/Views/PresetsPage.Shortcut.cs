// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using Microsoft.UI.Xaml;
using Noxel.App.Services;

namespace Noxel.App.Views;

/// <summary>Presets page: the desktop shortcut for a preset. (Game profiles moved to their own page, GamesPage.)</summary>
public sealed partial class PresetsPage
{
    private void OnDesktopShortcut(object sender, RoutedEventArgs e)
    {
        if (_sel is null) return;
        if (EditorDirty && !SaveEditor(quiet: true)) return;   // the shortcut is named after the preset as shown
        var err = _c.CreatePresetShortcut(_sel);
        _c.Raise(_sel.Name, err ?? $"A \"NOXEL - {_sel.Name}\" shortcut is on your desktop. Opening it applies this preset.", err is null ? NoticeKind.Success : NoticeKind.Error);
    }
}
