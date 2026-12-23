// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

namespace Noxel.Core.Display;

/// <summary>
/// The dead pixel test: steady full-screen colors, one at a time. The color only changes when you click or press a
/// key, so the screen never flashes.
/// </summary>
public static class PixelTest
{
    public sealed record TestColor(string Name, byte R, byte G, byte B, string Tip);

    public static IReadOnlyList<TestColor> Colors { get; } = new[]
    {
        new TestColor("Black", 0, 0, 0, "Look for pixels that stay lit (stuck pixels)."),
        new TestColor("White", 255, 255, 255, "Look for black or dark dots (dead pixels)."),
        new TestColor("Red", 255, 0, 0, "Look for dots that aren't red."),
        new TestColor("Green", 0, 255, 0, "Look for dots that aren't green."),
        new TestColor("Blue", 0, 0, 255, "Look for dots that aren't blue."),
        new TestColor("Gray", 128, 128, 128, "Look for dots that are brighter or darker than the rest."),
    };

    /// <summary>The color index after moving <paramref name="step"/> from <paramref name="index"/>, wrapping around.</summary>
    public static int Step(int index, int step)
    {
        int n = Colors.Count;
        return ((index + step) % n + n) % n;
    }
}
