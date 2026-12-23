// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using Noxel.Core.Color;
using Xunit;

namespace Noxel.Tests;

public class PreviewLookTests
{
    private static byte[] Gradient()
    {
        var px = new byte[256 * 4 * 3];
        for (int i = 0; i < 256; i++)
        {
            // grey ramp, then a red-ish and a blue-ish ramp
            int p = i * 4;
            px[p] = px[p + 1] = px[p + 2] = (byte)i; px[p + 3] = 255;
            p += 256 * 4;
            px[p] = (byte)(i / 4); px[p + 1] = (byte)(i / 2); px[p + 2] = (byte)i; px[p + 3] = 200;
            p += 256 * 4;
            px[p] = (byte)i; px[p + 1] = (byte)(i / 3); px[p + 2] = (byte)(i / 5); px[p + 3] = 10;
        }
        return px;
    }

    [Fact]
    public void Default_look_changes_nothing()
    {
        var src = Gradient();
        var dst = new byte[src.Length];
        PreviewLook.Apply(src, dst, ColorSettings.Default);
        Assert.Equal(src, dst);
    }

    [Fact]
    public void No_saturation_gives_grey()
    {
        var src = Gradient();
        var dst = new byte[src.Length];
        PreviewLook.Apply(src, dst, ColorSettings.Default with { Saturation = 0 });
        for (int p = 0; p < dst.Length; p += 4)
        {
            Assert.InRange(Math.Abs(dst[p] - dst[p + 1]), 0, 1);
            Assert.InRange(Math.Abs(dst[p + 1] - dst[p + 2]), 0, 1);
            Assert.Equal(src[p + 3], dst[p + 3]);
        }
    }

    [Fact]
    public void Warm_temperature_lowers_blue_on_white()
    {
        var src = new byte[] { 255, 255, 255, 255 };
        var dst = new byte[4];
        PreviewLook.Apply(src, dst, ColorSettings.Default with { Temperature = 80 });
        Assert.True(dst[0] < 230);   // blue
        Assert.Equal(255, dst[2]);   // red kept
    }

    [Fact]
    public void Gamma_and_dark_boost_lift_shadows()
    {
        var src = new byte[] { 40, 40, 40, 255 };
        var dst = new byte[4];
        PreviewLook.Apply(src, dst, ColorSettings.Default with { DarkBoost = 80 });
        Assert.True(dst[0] > 40 && dst[1] > 40 && dst[2] > 40);
    }

    [Fact]
    public void Vibrance_is_shown_as_saturation()
    {
        Assert.Equal(1.0, PreviewLook.VibranceSaturationFactor(50), 6);
        Assert.True(PreviewLook.VibranceSaturationFactor(100) > 1);
        Assert.True(PreviewLook.VibranceSaturationFactor(0) < 1);
        var src = new byte[] { 40, 120, 200, 255 };
        var more = new byte[4];
        PreviewLook.Apply(src, more, ColorSettings.Default with { Vibrance = 100 });
        Assert.True(more[2] - more[0] > src[2] - src[0]);
    }

    [Fact]
    public void Mismatched_sizes_are_refused()
    {
        Assert.Throws<ArgumentException>(() => PreviewLook.Apply(new byte[8], new byte[4], ColorSettings.Default));
    }
}

public class CustomBackgroundSettingsTests
{
    [Fact]
    public void Custom_background_keeps_a_good_path_and_clamps_strength()
    {
        var path = Path.Combine(Path.GetTempPath(), "bg.gif");
        var s = new Noxel.Core.Settings.AppSettings { Backdrop = "Custom", BackdropImage = path, BackdropImageOpacity = 5 }.Sanitized();
        Assert.Equal("Custom", s.Backdrop);
        Assert.Equal(path, s.BackdropImage);
        Assert.Equal(1, s.BackdropImageOpacity);
    }

    [Theory]
    [InlineData("bg.exe")]
    [InlineData("relative.gif")]
    public void Custom_background_drops_bad_files(string name)
    {
        var path = name.StartsWith("relative") ? name : Path.Combine(Path.GetTempPath(), name);
        var s = new Noxel.Core.Settings.AppSettings { Backdrop = "Custom", BackdropImage = path, BackdropImageOpacity = double.NaN }.Sanitized();
        Assert.Null(s.BackdropImage);
        Assert.Equal("Classic", s.Backdrop);
        Assert.Equal(0.6, s.BackdropImageOpacity);
    }
}
