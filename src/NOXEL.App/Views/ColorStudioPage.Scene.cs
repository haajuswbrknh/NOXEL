// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Noxel.Core.Color;
using Windows.Graphics.Imaging;

namespace Noxel.App.Views;

/// <summary>
/// The preview picture (rebuild, Dec 2026). While live preview is off, edits wait for Apply changes; this card shows
/// what they'd do on a sample scene (Assets/preview-scene.jpg), next to the original. Rendering is software only
/// (Core's PreviewLook, same order as the screen): it never touches the display.
/// </summary>
public sealed partial class ColorStudioPage
{
    private const int SceneWidth = 960;
    private byte[]? _sceneSource, _sceneTarget;
    private int _sceneW, _sceneH;
    private WriteableBitmap? _sceneAfter;
    private bool _sceneLoading, _sceneMissing, _sceneDragging;
    private double _sceneSplit = 0.5;
    private ColorSettings? _sceneShown;
    private DispatcherQueueTimer? _sceneTimer;

    /// <summary>Called whenever the apply state changes: shows the card with live preview off and redraws it.</summary>
    private void UpdateScenePreview()
    {
        bool show = !App.Settings.LivePreview && !_sceneMissing;
        PreviewCard.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        PreviewNote.Text = _c.ColorEnabled
            ? "Your changes on a sample picture before you apply them. Your screen's current look also tints this picture."
            : "Your changes on a sample picture before you apply them. Drag the line to compare.";
        if (_sceneSource is null) { _ = LoadSceneAsync(); return; }
        if (_sceneShown is not null && _sceneShown == _pending) return;
        _sceneTimer ??= CreateSceneTimer();
        _sceneTimer.Stop();
        _sceneTimer.Start();   // coalesces slider drags: one redraw per ~30 ms at most
    }

    private DispatcherQueueTimer CreateSceneTimer()
    {
        var t = DispatcherQueue.CreateTimer();
        t.Interval = TimeSpan.FromMilliseconds(30);
        t.IsRepeating = false;
        t.Tick += (_, _) => RenderScene();
        return t;
    }

    private async Task LoadSceneAsync()
    {
        if (_sceneLoading) return;
        _sceneLoading = true;
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "preview-scene.jpg");
            if (!File.Exists(path)) { _sceneMissing = true; PreviewCard.Visibility = Visibility.Collapsed; return; }
            var file = await global::Windows.Storage.StorageFile.GetFileFromPathAsync(path);
            using var stream = await file.OpenReadAsync();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            int w = (int)Math.Min(SceneWidth, decoder.PixelWidth);
            int h = (int)Math.Round(decoder.PixelHeight * (double)w / decoder.PixelWidth);
            var transform = new BitmapTransform { ScaledWidth = (uint)w, ScaledHeight = (uint)h, InterpolationMode = BitmapInterpolationMode.Fant };
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            _sceneSource = data.DetachPixelData();
            _sceneTarget = new byte[_sceneSource.Length];
            _sceneW = w; _sceneH = h;

            var original = new WriteableBitmap(w, h);
            using (var s = original.PixelBuffer.AsStream()) s.Write(_sceneSource, 0, _sceneSource.Length);
            original.Invalidate();
            PreviewOriginal.Source = original;
            _sceneAfter = new WriteableBitmap(w, h);
            PreviewAfter.Source = _sceneAfter;
            RenderScene();
            PlaceSceneDivider();
        }
        catch (Exception ex)
        {
            // The picture is a convenience: without it the card simply doesn't show.
            _sceneMissing = true;
            PreviewCard.Visibility = Visibility.Collapsed;
            Noxel.Core.Infrastructure.Log.Warn($"Preview picture couldn't load: {ex.Message}");
        }
        finally { _sceneLoading = false; }
    }

    private void RenderScene()
    {
        if (_sceneSource is null || _sceneTarget is null || _sceneAfter is null) return;
        var look = _pending;
        PreviewLook.Apply(_sceneSource, _sceneTarget, look);
        using (var s = _sceneAfter.PixelBuffer.AsStream()) s.Write(_sceneTarget, 0, _sceneTarget.Length);
        _sceneAfter.Invalidate();
        _sceneShown = look;
    }

    // ----------------------------------------------------------------- comparison line

    private void OnPreviewSize(object sender, SizeChangedEventArgs e) => PlaceSceneDivider();

    private void PlaceSceneDivider()
    {
        double w = PreviewFrame.ActualWidth, h = PreviewFrame.ActualHeight;
        if (w <= 0) return;
        bool split = PreviewSplitToggle.IsChecked == true;
        double x = split ? Math.Round(w * _sceneSplit) : 0;
        PreviewAfter.Clip = new RectangleGeometry { Rect = new global::Windows.Foundation.Rect(x, 0, Math.Max(0, w - x), h) };
        PreviewDivider.Visibility = split ? Visibility.Visible : Visibility.Collapsed;
        PreviewDivider.Margin = new Thickness(x - 1, 0, 0, 0);
        PreviewLabelBefore.Visibility = split && _sceneSplit > 0.12 ? Visibility.Visible : Visibility.Collapsed;
        PreviewLabelAfter.Visibility = !split || _sceneSplit < 0.88 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPreviewSplitToggle(object sender, RoutedEventArgs e)
    {
        PreviewSplitToggle.Content = PreviewSplitToggle.IsChecked == true ? "Side by side" : "Changes only";
        PlaceSceneDivider();
    }

    private void MoveSceneSplit(double fraction)
    {
        _sceneSplit = Math.Clamp(fraction, 0, 1);
        PlaceSceneDivider();
    }

    private void OnPreviewPressed(object sender, PointerRoutedEventArgs e)
    {
        if (PreviewSplitToggle.IsChecked != true || PreviewFrame.ActualWidth <= 0) return;
        _sceneDragging = PreviewFrame.CapturePointer(e.Pointer);
        PreviewFocus.Focus(FocusState.Pointer);
        MoveSceneSplit(e.GetCurrentPoint(PreviewFrame).Position.X / PreviewFrame.ActualWidth);
        e.Handled = true;
    }

    private void OnPreviewMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_sceneDragging) return;
        MoveSceneSplit(e.GetCurrentPoint(PreviewFrame).Position.X / PreviewFrame.ActualWidth);
    }

    private void OnPreviewReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_sceneDragging) return;
        _sceneDragging = false;
        PreviewFrame.ReleasePointerCaptures();
    }

    private void OnPreviewKey(object sender, KeyRoutedEventArgs e)
    {
        if (PreviewSplitToggle.IsChecked != true) return;
        double step = 0.05;
        if (e.Key == global::Windows.System.VirtualKey.Left) { MoveSceneSplit(_sceneSplit - step); e.Handled = true; }
        else if (e.Key == global::Windows.System.VirtualKey.Right) { MoveSceneSplit(_sceneSplit + step); e.Handled = true; }
        else if (e.Key == global::Windows.System.VirtualKey.Home) { MoveSceneSplit(0); e.Handled = true; }
        else if (e.Key == global::Windows.System.VirtualKey.End) { MoveSceneSplit(1); e.Handled = true; }
    }
}
