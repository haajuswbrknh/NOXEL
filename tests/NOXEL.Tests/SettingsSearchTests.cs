// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using Noxel.Core.Infrastructure;
using Xunit;

namespace Noxel.Tests;

public class SettingsSearchTests
{
    [Fact]
    public void Empty_or_blank_search_matches_every_row()
    {
        Assert.Empty(SettingsSearch.Words(null));
        Assert.Empty(SettingsSearch.Words("   \t "));
        Assert.True(SettingsSearch.Matches("Theme", SettingsSearch.Words("")));
    }

    [Fact]
    public void Every_word_must_match_in_any_case()
    {
        var row = "Global shortcuts hotkeys keyboard keybind";
        Assert.True(SettingsSearch.Matches(row, SettingsSearch.Words("KEYBIND  global")));
        Assert.False(SettingsSearch.Matches(row, SettingsSearch.Words("keybind color")));
    }

    [Fact]
    public void Tabs_and_double_spaces_split_words()
    {
        Assert.Equal(["night", "light"], SettingsSearch.Words("night\t light"));
    }
}
