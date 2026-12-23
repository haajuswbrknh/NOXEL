// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

namespace Noxel.Core.Games;

/// <summary>One game (or any app) and the preset NOXEL turns on while it runs.</summary>
public sealed class GameProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>The program's process name, lower case and without ".exe" (for example "valorant-win64-shipping").</summary>
    public string Process { get; set; } = "";
    /// <summary>The name shown in NOXEL (for example "VALORANT").</summary>
    public string Name { get; set; } = "";
    public Guid PresetId { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>
    /// Full path of the game's .exe when NOXEL knows it (added by browsing, or read from the running program's image name).
    /// Only used to show the game's own icon; matching is by <see cref="Process"/>.
    /// </summary>
    public string? ExePath { get; set; }
}

/// <summary>
/// Game profiles: when a listed program comes to the front, its preset is applied; when it closes, the look from
/// before it started comes back. NOXEL only reads which program is in front (no injection, no game memory access).
/// </summary>
public sealed class GameProfileSettings
{
    public const int MaxProfiles = 64;

    public bool Enabled { get; set; } = true;
    /// <summary>Put the previous look back when the game closes.</summary>
    public bool RestoreWhenClosed { get; set; } = true;
    public List<GameProfile> Profiles { get; set; } = new();

    public GameProfileSettings Sanitized()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var clean = new List<GameProfile>();
        foreach (var p in Profiles ?? new())
        {
            if (p is null) continue;
            p.Process = GameProcess.Normalize(p.Process);
            if (p.Process.Length == 0 || p.PresetId == Guid.Empty || !seen.Add(p.Process)) continue;
            if (p.Id == Guid.Empty) p.Id = Guid.NewGuid();
            p.Name = string.IsNullOrWhiteSpace(p.Name) ? GameProcess.FriendlyName(p.Process) : p.Name.Trim();
            if (p.Name.Length > 64) p.Name = p.Name[..64];
            if (p.ExePath is { } path && (path.Length > 520 || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                          || GameProcess.Normalize(path) != p.Process))
                p.ExePath = null;
            clean.Add(p);
            if (clean.Count == MaxProfiles) break;
        }
        Profiles = clean;
        return this;
    }

    /// <summary>The enabled profile for a process name (any form: path, "Name.exe" or "name"), or null.</summary>
    public GameProfile? Find(string? process)
    {
        if (!Enabled) return null;
        var key = GameProcess.Normalize(process);
        if (key.Length == 0) return null;
        return Profiles.FirstOrDefault(p => p.Enabled && p.Process == key);
    }
}

public static class GameProcess
{
    /// <summary>"C:\Games\VALORANT-Win64-Shipping.exe", "VALORANT-Win64-Shipping.exe" and "valorant-win64-shipping" all
    /// become "valorant-win64-shipping".</summary>
    public static string Normalize(string? exeOrName)
    {
        if (string.IsNullOrWhiteSpace(exeOrName)) return "";
        var s = exeOrName.Trim().Trim('"');
        int slash = Math.Max(s.LastIndexOf('\\'), s.LastIndexOf('/'));
        if (slash >= 0) s = s[(slash + 1)..];
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        return s.Trim().ToLowerInvariant();
    }

    private static readonly string[] Suffixes = { "-win64-shipping", "-wingdk-shipping", "-win64", "-shipping", "_x64", "x64", "_dx12", "_dx11", "-dx12", "-dx11" };

    /// <summary>A readable name from a process name, used until the user types their own.</summary>
    public static string FriendlyName(string? process)
    {
        var s = Normalize(process);
        foreach (var suf in Suffixes)
            if (s.Length > suf.Length && s.EndsWith(suf, StringComparison.Ordinal)) { s = s[..^suf.Length]; break; }
        if (s.Length == 0) return "Game";
        var words = s.Replace('_', ' ').Replace('-', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
    }

    /// <summary>Programs that are never offered as games (Windows itself, NOXEL, common tools).</summary>
    public static bool IsSystem(string? process) => Normalize(process) is "" or "explorer" or "noxel" or "applicationframehost"
        or "shellexperiencehost" or "startmenuexperiencehost" or "searchhost" or "textinputhost" or "systemsettings"
        or "lockapp" or "taskmgr" or "dwm" or "sihost" or "ctfmon" or "widgets" or "searchapp";
}

public enum GameActionKind { None, Apply, Restore }

/// <param name="SaveRestorePoint">True for the first game of a session: remember the look from before it.</param>
public readonly record struct GameAction(GameActionKind Kind, GameProfile? Profile = null, bool SaveRestorePoint = false);

/// <summary>
/// Decides what to do when the program in front changes or a game closes. The preset stays on while the game runs,
/// including when you switch away from it; the look from before comes back when the game closes.
/// </summary>
public sealed class GameSession
{
    public GameProfile? Active { get; private set; }
    public int ActivePid { get; private set; }

    public GameAction OnForeground(GameProfileSettings settings, string? process, int pid)
    {
        var p = settings.Find(process);
        if (p is null || pid <= 0) return default;
        if (Active is { } a && a.Id == p.Id && ActivePid == pid) return default;
        bool first = Active is null;
        Active = p;
        ActivePid = pid;
        return new GameAction(GameActionKind.Apply, p, first);
    }

    public GameAction OnExited(GameProfileSettings settings, int pid)
    {
        if (Active is not { } a || pid != ActivePid) return default;
        Active = null;
        ActivePid = 0;
        return settings.RestoreWhenClosed ? new GameAction(GameActionKind.Restore, a) : default;
    }

    public void Reset() { Active = null; ActivePid = 0; }
}

/// <summary>Moves through presets in order for the next/previous preset shortcuts.</summary>
public static class PresetCycle
{
    /// <summary>The preset after (step 1) or before (step -1) <paramref name="current"/>, wrapping around.
    /// When nothing is active, next starts at the first and previous at the last.</summary>
    public static Guid? Step(IReadOnlyList<Guid> order, Guid? current, int step)
    {
        if (order.Count == 0) return null;
        int i = current is { } c ? IndexOf(order, c) : -1;
        if (i < 0) return step >= 0 ? order[0] : order[^1];
        int n = order.Count;
        return order[((i + step) % n + n) % n];
    }

    private static int IndexOf(IReadOnlyList<Guid> list, Guid id)
    {
        for (int i = 0; i < list.Count; i++) if (list[i] == id) return i;
        return -1;
    }
}
