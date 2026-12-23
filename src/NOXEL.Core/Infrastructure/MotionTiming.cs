// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

namespace Noxel.Core.Infrastructure;

/// <summary>
/// Timing for the staggered page entrance: a page's sections arrive one after another, quickly enough that the whole
/// entrance still feels like one motion. Kept here (not in the app) so it can be tested.
/// </summary>
public static class MotionTiming
{
    /// <summary>Gap between one section and the next.</summary>
    public const int SectionStaggerMs = 35;

    /// <summary>Length of one section's fade-and-rise.</summary>
    public const int SectionMs = 200;

    /// <summary>The whole entrance, last section included, ends within this.</summary>
    public const int EntranceBudgetMs = 320;

    /// <summary>Sections after this many appear with the page; long pages don't trickle in.</summary>
    public const int MaxStaggeredSections = 8;

    /// <summary>Rise of each section, in pixels.</summary>
    public const float SectionRisePx = 6f;

    /// <summary>Delay before section <paramref name="index"/>, capped so the entrance stays within budget.</summary>
    public static int SectionDelayMs(int index) =>
        (int)Math.Min((long)Math.Max(0, index) * SectionStaggerMs, EntranceBudgetMs - SectionMs);
}
