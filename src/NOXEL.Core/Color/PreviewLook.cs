// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

namespace Noxel.Core.Color;

/// <summary>
/// Applies a look to a picture in software, for Color Studio's preview while live preview is off: the color matrix
/// (saturation, contrast, brightness, temperature) first, then the gamma ramp (curves, Dark Boost, Highlights, gamma),
/// the same order as on screen. Digital vibrance is a driver feature, so it is approximated as extra saturation.
/// </summary>
public static class PreviewLook
{
    /// <summary>How strongly the 0..100 vibrance scale is shown in the preview (50 = no change).</summary>
    public static double VibranceSaturationFactor(double vibrance) =>
        1 + (ColorSettings.VibranceRange.Clamp(vibrance) - 50) / 50.0 * 0.5;

    /// <summary>
    /// Writes <paramref name="source"/> (BGRA, 8 bits per channel) with the look applied into <paramref name="target"/>.
    /// Alpha is copied. Both spans must be the same length, a multiple of 4.
    /// </summary>
    public static void Apply(ReadOnlySpan<byte> source, Span<byte> target, ColorSettings look)
    {
        if (source.Length != target.Length || source.Length % 4 != 0)
            throw new ArgumentException("Source and target must be the same size, in whole BGRA pixels.");
        look = look.Clamped();
        var withVibrance = look with { Saturation = look.Saturation * VibranceSaturationFactor(look.Vibrance) };
        var m = ColorMath.BuildColorMatrix(withVibrance with { Saturation = Math.Clamp(withVibrance.Saturation, 0, ColorSettings.SaturationRange.Max) });
        var ramp = ColorMath.BuildRamp(look);
        Span<byte> lut = stackalloc byte[768];
        for (int i = 0; i < 768; i++) lut[i] = (byte)(ramp[i] >> 8);

        // Row-vector matrix: out_j = sum_i in_i * m[i*5+j] + m[20+j].
        float r0 = m[0], r1 = m[1], r2 = m[2], g0 = m[5], g1 = m[6], g2 = m[7], b0 = m[10], b1 = m[11], b2 = m[12];
        float o0 = m[20], o1 = m[21], o2 = m[22];
        const float inv = 1f / 255f;
        for (int p = 0; p < source.Length; p += 4)
        {
            float b = source[p] * inv, g = source[p + 1] * inv, r = source[p + 2] * inv;
            float nr = r * r0 + g * g0 + b * b0 + o0;
            float ng = r * r1 + g * g1 + b * b1 + o1;
            float nb = r * r2 + g * g2 + b * b2 + o2;
            target[p + 2] = lut[Index(nr)];
            target[p + 1] = lut[256 + Index(ng)];
            target[p] = lut[512 + Index(nb)];
            target[p + 3] = source[p + 3];
        }
    }

    private static int Index(float v) => v <= 0 ? 0 : v >= 1 ? 255 : (int)(v * 255f + 0.5f);
}
