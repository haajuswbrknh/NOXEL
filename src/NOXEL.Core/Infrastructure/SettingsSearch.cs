// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

namespace Noxel.Core.Infrastructure;

/// <summary>How "Find a setting" decides whether a row matches: every typed word must appear in the row's text.</summary>
public static class SettingsSearch
{
    public static string[] Words(string? query) =>
        (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool Matches(string rowText, IReadOnlyCollection<string> words) =>
        words.All(w => rowText.Contains(w, StringComparison.OrdinalIgnoreCase));
}
