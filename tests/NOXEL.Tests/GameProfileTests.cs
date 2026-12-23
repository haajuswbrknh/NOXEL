// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using System.Text.Json;
using Noxel.Core.Games;
using Noxel.Core.Hotkeys;
using Noxel.Core.Infrastructure;
using Noxel.Core.Settings;
using Xunit;

namespace Noxel.Tests;

public class GameProfileTests
{
    private static readonly Guid Competitive = new("6f1d1b8e-0000-4000-8000-000000000006");
    private static readonly Guid Vibrant = new("6f1d1b8e-0000-4000-8000-000000000003");

    private static GameProfileSettings Settings(params (string Process, Guid Preset)[] games) => new GameProfileSettings
    {
        Profiles = games.Select(g => new GameProfile { Process = g.Process, PresetId = g.Preset }).ToList(),
    }.Sanitized();

    [Theory]
    [InlineData(@"C:\Riot Games\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe", "valorant-win64-shipping")]
    [InlineData("VALORANT-Win64-Shipping.exe", "valorant-win64-shipping")]
    [InlineData("valorant-win64-shipping", "valorant-win64-shipping")]
    [InlineData("  \"cs2.EXE\" ", "cs2")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Process_names_are_normalized(string? input, string expected) =>
        Assert.Equal(expected, GameProcess.Normalize(input));

    [Theory]
    [InlineData("VALORANT-Win64-Shipping", "Valorant")]
    [InlineData("FortniteClient-Win64-Shipping", "Fortniteclient")]
    [InlineData("r5apex_dx12", "R5apex")]
    [InlineData("cs2", "Cs2")]
    [InlineData("", "Game")]
    public void Friendly_names_drop_build_suffixes(string process, string expected) =>
        Assert.Equal(expected, GameProcess.FriendlyName(process));

    [Fact]
    public void Windows_and_noxel_are_never_games()
    {
        Assert.True(GameProcess.IsSystem("explorer.exe"));
        Assert.True(GameProcess.IsSystem("NOXEL"));
        Assert.False(GameProcess.IsSystem("VALORANT-Win64-Shipping"));
    }

    [Fact]
    public void Sanitize_drops_duplicates_blanks_and_profiles_without_a_preset()
    {
        var s = new GameProfileSettings
        {
            Profiles =
            {
                new GameProfile { Process = "VALORANT-Win64-Shipping.exe", PresetId = Competitive },
                new GameProfile { Process = "valorant-win64-shipping", PresetId = Vibrant },
                new GameProfile { Process = "  ", PresetId = Vibrant },
                new GameProfile { Process = "cs2", PresetId = Guid.Empty },
            },
        }.Sanitized();
        var only = Assert.Single(s.Profiles);
        Assert.Equal("valorant-win64-shipping", only.Process);
        Assert.Equal(Competitive, only.PresetId);
        Assert.Equal("Valorant", only.Name);
    }

    [Fact]
    public void Find_ignores_disabled_profiles_and_the_master_switch()
    {
        var s = Settings(("VALORANT-Win64-Shipping", Competitive));
        Assert.NotNull(s.Find("VALORANT-Win64-Shipping.exe"));
        s.Profiles[0].Enabled = false;
        Assert.Null(s.Find("VALORANT-Win64-Shipping"));
        s.Profiles[0].Enabled = true;
        s.Enabled = false;
        Assert.Null(s.Find("VALORANT-Win64-Shipping"));
    }

    [Fact]
    public void Game_in_front_applies_its_preset_once_and_saves_the_look_from_before()
    {
        var s = Settings(("valorant-win64-shipping", Competitive));
        var session = new GameSession();
        Assert.Equal(GameActionKind.None, session.OnForeground(s, "chrome", 10).Kind);
        var a = session.OnForeground(s, "VALORANT-Win64-Shipping", 42);
        Assert.Equal(GameActionKind.Apply, a.Kind);
        Assert.True(a.SaveRestorePoint);
        Assert.Equal(Competitive, a.Profile!.PresetId);
        // Alt-tab away and back: the preset stays on and is not applied again.
        Assert.Equal(GameActionKind.None, session.OnForeground(s, "discord", 7).Kind);
        Assert.Equal(GameActionKind.None, session.OnForeground(s, "VALORANT-Win64-Shipping", 42).Kind);
        Assert.Equal(42, session.ActivePid);
    }

    [Fact]
    public void Closing_the_game_restores_and_only_for_the_game_that_is_on()
    {
        var s = Settings(("valorant-win64-shipping", Competitive));
        var session = new GameSession();
        session.OnForeground(s, "VALORANT-Win64-Shipping", 42);
        Assert.Equal(GameActionKind.None, session.OnExited(s, 99).Kind);
        var r = session.OnExited(s, 42);
        Assert.Equal(GameActionKind.Restore, r.Kind);
        Assert.Null(session.Active);
    }

    [Fact]
    public void No_restore_when_turned_off()
    {
        var s = Settings(("valorant-win64-shipping", Competitive));
        s.RestoreWhenClosed = false;
        var session = new GameSession();
        session.OnForeground(s, "VALORANT-Win64-Shipping", 42);
        Assert.Equal(GameActionKind.None, session.OnExited(s, 42).Kind);
        Assert.Null(session.Active);
    }

    [Fact]
    public void Switching_games_keeps_the_first_restore_point()
    {
        var s = Settings(("valorant-win64-shipping", Competitive), ("cs2", Vibrant));
        var session = new GameSession();
        Assert.True(session.OnForeground(s, "VALORANT-Win64-Shipping", 42).SaveRestorePoint);
        var second = session.OnForeground(s, "cs2", 77);
        Assert.Equal(GameActionKind.Apply, second.Kind);
        Assert.False(second.SaveRestorePoint);
        Assert.Equal(Vibrant, second.Profile!.PresetId);
        // The first game closing no longer matters; the second one closing restores.
        Assert.Equal(GameActionKind.None, session.OnExited(s, 42).Kind);
        Assert.Equal(GameActionKind.Restore, session.OnExited(s, 77).Kind);
    }

    [Fact]
    public void Game_profiles_round_trip_in_settings()
    {
        var settings = new AppSettings().Sanitized();
        settings.GameProfiles.Profiles.Add(new GameProfile { Process = "VALORANT-Win64-Shipping.exe", Name = "VALORANT", PresetId = Competitive });
        settings.GameProfiles.RestoreWhenClosed = false;
        var json = JsonSerializer.Serialize(settings.Sanitized(), NoxelJson.Options);
        var back = JsonSerializer.Deserialize<AppSettings>(json, NoxelJson.Options)!.Sanitized();
        var p = Assert.Single(back.GameProfiles.Profiles);
        Assert.Equal("valorant-win64-shipping", p.Process);
        Assert.Equal("VALORANT", p.Name);
        Assert.False(back.GameProfiles.RestoreWhenClosed);
    }

    [Fact]
    public void Settings_without_game_profiles_still_load()
    {
        var s = JsonSerializer.Deserialize<AppSettings>("""{"version":3,"gameProfiles":null}""", NoxelJson.Options)!.Sanitized();
        Assert.True(s.GameProfiles.Enabled);
        Assert.Empty(s.GameProfiles.Profiles);
    }

    [Fact]
    public void Preset_cycle_wraps_both_ways()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
        var order = new[] { a, b, c };
        Assert.Equal(b, PresetCycle.Step(order, a, 1));
        Assert.Equal(a, PresetCycle.Step(order, c, 1));
        Assert.Equal(c, PresetCycle.Step(order, a, -1));
        Assert.Equal(a, PresetCycle.Step(order, null, 1));
        Assert.Equal(c, PresetCycle.Step(order, null, -1));
        Assert.Equal(a, PresetCycle.Step(order, Guid.NewGuid(), 1));
        Assert.Null(PresetCycle.Step(Array.Empty<Guid>(), a, 1));
    }

    [Fact]
    public void Pixel_test_starts_on_black_and_wraps_both_ways()
    {
        var colors = Noxel.Core.Display.PixelTest.Colors;
        Assert.Equal("Black", colors[0].Name);
        Assert.Contains(colors, c => c.Name == "White");
        Assert.Equal(1, Noxel.Core.Display.PixelTest.Step(0, 1));
        Assert.Equal(colors.Count - 1, Noxel.Core.Display.PixelTest.Step(0, -1));
        Assert.Equal(0, Noxel.Core.Display.PixelTest.Step(colors.Count - 1, 1));
    }

    [Fact]
    public void Next_and_previous_preset_shortcuts_start_off_and_survive_a_save()
    {
        var s = new AppSettings().Sanitized();
        Assert.False(s.Hotkeys[HotkeyAction.NextPreset].Enabled);
        Assert.Equal("Ctrl + Alt + PageDown", s.Hotkeys[HotkeyAction.NextPreset].Gesture);
        s.Hotkeys[HotkeyAction.PreviousPreset] = new HotkeyBinding { Gesture = "Ctrl + Alt + F7", Enabled = true };
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s, NoxelJson.Options), NoxelJson.Options)!.Sanitized();
        Assert.Equal("Ctrl + Alt + F7", back.Hotkeys[HotkeyAction.PreviousPreset].Gesture);
        Assert.True(back.Hotkeys[HotkeyAction.PreviousPreset].Enabled);
    }
}

public class RebuildSettingsTests
{
    [Fact]
    public void Exe_path_must_match_the_process()
    {
        var s = new Noxel.Core.Games.GameProfileSettings
        {
            Profiles =
            {
                new Noxel.Core.Games.GameProfile { Process = "game", PresetId = Guid.NewGuid(), ExePath = @"C:\Games\Game.exe" },
                new Noxel.Core.Games.GameProfile { Process = "other", PresetId = Guid.NewGuid(), ExePath = @"C:\Games\Game.exe" },
                new Noxel.Core.Games.GameProfile { Process = "third", PresetId = Guid.NewGuid(), ExePath = @"C:\Games\third.txt" },
            },
        }.Sanitized();
        Assert.Equal(@"C:\Games\Game.exe", s.Profiles[0].ExePath);
        Assert.Null(s.Profiles[1].ExePath);
        Assert.Null(s.Profiles[2].ExePath);
    }

    [Fact]
    public void Telegram_card_returns_after_an_update()
    {
        var s = new Noxel.Core.Settings.AppSettings();
        Assert.True(s.CommunityCardVisible("1.2.0"));
        s.CommunityCardDismissedVersion = "1.2.0";
        Assert.False(s.CommunityCardVisible("1.2.0"));
        Assert.True(s.CommunityCardVisible("1.3.0"));
    }

    [Fact]
    public void Seen_badges_are_cleaned()
    {
        var s = new Noxel.Core.Settings.AppSettings { SeenNewBadges = new() { "preview-picture", "preview-picture", "", new string('x', 80) } };
        s.Sanitized();
        Assert.Equal(new[] { "preview-picture" }, s.SeenNewBadges);
    }

    [Fact]
    public void Unknown_or_removed_backdrop_falls_back_to_classic()
    {
        var s = new Noxel.Core.Settings.AppSettings { Backdrop = "Lava" }.Sanitized();
        Assert.Equal("Classic", s.Backdrop);
        // The liquid themes were removed (Dec 22, 2026): a saved one goes back to Classic.
        var t = new Noxel.Core.Settings.AppSettings { Backdrop = "Aurora" }.Sanitized();
        Assert.Equal("Classic", t.Backdrop);
    }
}
