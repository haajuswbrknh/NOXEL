// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace Noxel.App.Animations;

/// <summary>
/// The user's own window background: a picture or an animated GIF they chose (Settings › Appearance › Background),
/// filling the window behind NOXEL's glass at the strength they set. A GIF stops on its frame whenever the background
/// should hold still (<see cref="SetMoving"/>), and it steps back in Color Studio (<see cref="SetDimmed"/>).
/// (Until Dec 22, 2026 this also drew "liquid" themes in code; those were removed.)
/// </summary>
public sealed class PictureBackdrop : Grid
{
    private readonly Image _picture = new() { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    // Keeps text readable on bright pictures: darker at the top, where the page titles and the status pill are.
    private readonly Rectangle _scrim = new() { Fill = TopScrim(), Opacity = 0.7 };
    private string? _path;
    private bool _moving;

    public PictureBackdrop()
    {
        IsHitTestVisible = false;
        Background = new SolidColorBrush(Color.FromArgb(255, 4, 7, 14));
        Children.Add(_picture);
        Children.Add(_scrim);
    }

    /// <summary>Shows <paramref name="path"/> at <paramref name="strength"/> (0.1-1). Safe to call repeatedly.</summary>
    public void Apply(string? path, double strength)
    {
        _picture.Opacity = Math.Clamp(strength, 0.1, 1);
        if (path == _path) { UpdateGif(); return; }
        _path = path;
        _picture.Source = null;
        if (path is not null && File.Exists(path))
        {
            // BitmapImage plays animated GIFs; decoding at window width keeps memory down for big pictures.
            var bmp = new BitmapImage { AutoPlay = _moving, DecodePixelWidth = 1920 };
            bmp.UriSource = new Uri(path);
            _picture.Source = bmp;
        }
        UpdateGif();
    }

    /// <summary>Motion on or off: a GIF plays or stops on its frame.</summary>
    public void SetMoving(bool moving)
    {
        if (moving == _moving) return;
        _moving = moving;
        UpdateGif();
    }

    /// <summary>Dimmed: the background steps back (Color Studio, where it mustn't sway how colors look).</summary>
    public void SetDimmed(bool dimmed) => Opacity = dimmed ? 0.35 : 1;

    private void UpdateGif()
    {
        if (_picture.Source is not BitmapImage { IsAnimatedBitmap: true } gif) return;
        try { if (_moving) gif.Play(); else gif.Stop(); }
        catch { /* decoration only */ }
    }

    private static LinearGradientBrush TopScrim()
    {
        var b = new LinearGradientBrush { StartPoint = new global::Windows.Foundation.Point(0, 0), EndPoint = new global::Windows.Foundation.Point(0, 1) };
        b.GradientStops.Add(new GradientStop { Color = Color.FromArgb(150, 0, 0, 0), Offset = 0 });
        b.GradientStops.Add(new GradientStop { Color = Color.FromArgb(110, 0, 0, 0), Offset = 0.22 });
        b.GradientStops.Add(new GradientStop { Color = Color.FromArgb(40, 0, 0, 0), Offset = 0.55 });
        b.GradientStops.Add(new GradientStop { Color = Color.FromArgb(40, 0, 0, 0), Offset = 1 });
        return b;
    }
}
