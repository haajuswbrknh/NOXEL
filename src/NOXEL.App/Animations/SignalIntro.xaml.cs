// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace Noxel.App.Animations;

/// <summary>
/// "Signal", NOXEL's intro: a screen switching on. The approved N Eye artwork (noxel-mark-body.png and
/// noxel-mark-star.png, cut from the app icon) is used as is; everything else is plain shapes.
///
/// Timeline (seconds)
///   0.10–0.35  Power: one pixel lights in the dark.
///   0.35–0.75  Scan: the pixel stretches into a thin scan line.
///   0.70–1.25  Picture: the line opens into red, green and blue bars, one after another.
///   1.25–1.65  Mix: the bars fold into the middle and become white light.
///   1.50–2.30  Mark: the N Eye forms out of the light; its star turns in, with a soft glow.
///   2.00–2.85  Name: N-O-X-E-L arrive one letter at a time, and a spectrum line draws under them.
///   then       Hand-off (0.7 s): the mark flies to the sidebar's mark while the interface fades in. It only starts
///              once the app is ready; until then the star's glow breathes slowly.
///
/// Every animation is a composition KeyFrameAnimation: compositor thread, time-based (smooth at any refresh rate),
/// no UI-thread work and no allocation per frame. Reduced motion skips the intro entirely (ThemeService.IntroAllowed).
/// </summary>
public sealed partial class SignalIntro : UserControl
{
    private const double ArtW = 862, ArtH = 468;
    private static readonly Vector2 StarCenter = new(426f / 862f, 262f / 468f);
    private const float HandoffSeconds = 0.7f;

    private Compositor? _c;
    private bool _started, _formed, _backendReady, _handingOff, _finished;
    private Visual? _stage, _pixel, _flash, _halo, _body, _star, _underline, _backdrop, _hint, _letters;
    private Visual[] _bars = Array.Empty<Visual>();
    private Visual[] _chars = Array.Empty<Visual>();
    private float _w, _h;

    public event EventHandler? Finished;
    /// <summary>Raised once the starting state is set and the timeline is running (the window can be shown now).</summary>
    public event EventHandler? Started;
    /// <summary>Raised when the hand-off starts: the host fades the real interface in at the same time.</summary>
    public event EventHandler? HandoffStarting;
    /// <summary>Where the sidebar's mark sits (in this control's coordinates), for the hand-off flight.</summary>
    public Func<global::Windows.Foundation.Rect?>? HandoffTarget { get; set; }

    public SignalIntro()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        PointerPressed += (_, _) => Skip();
        KeyDown += (_, _) => Skip();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started) return;
        _started = true;
        Focus(FocusState.Programmatic);
        Layout(Math.Max(ActualWidth, 400), Math.Max(ActualHeight, 300));
        // Start after the first layout pass so element sizes (and composition center points) are final.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Begin);
    }

    // ----------------------------------------------------------------- layout

    private void Layout(double width, double height)
    {
        double w = Math.Clamp(Math.Min(width * 0.5, height * 0.9), 280, 640);
        double h = Math.Round(w * 0.5);
        _w = (float)w; _h = (float)h;
        Screen.Width = w;
        Screen.Height = h;
        // The bars are a calm test card inside the picture area, not wall-to-wall blocks.
        Bars.Width = Math.Round(w * 0.62);
        Bars.Height = Math.Round(h * 0.6);

        double mw = Math.Round(w * 0.66), mh = mw * ArtH / ArtW;
        Body.Width = Star.Width = mw;
        Body.Height = Star.Height = mh;
        Flash.Width = Flash.Height = w * 0.8;
        // Taller than the picture area: negative margins keep its layout slot inside, so it is never clipped square.
        double over = Math.Max(0, (w * 0.8 - h) / 2);
        Flash.Margin = new Thickness(0, -over, 0, -over);
        Halo.Width = Halo.Height = mw * 0.5;
        Halo.Margin = new Thickness((StarCenter.X - 0.5) * mw * 2, (StarCenter.Y - 0.5) * mh * 2, 0, 0);

        double fs = Math.Round(w * 0.075);
        foreach (var t in new[] { L0, L1, L2, L3, L4 }) t.FontSize = fs;
        Letters.Spacing = Math.Round(fs * 0.42);
        Letters.Margin = new Thickness(0, Math.Round(h * 0.02), 0, 0);
        Underline.Width = fs * 5.6;
        Underline.Margin = new Thickness(0, Math.Round(fs * 0.35), 0, 0);
    }

    // ----------------------------------------------------------------- animation

    private static Visual V(UIElement e)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(e, true);
        return ElementCompositionPreview.GetElementVisual(e);
    }

    private static Vector3 Center(FrameworkElement e) => new((float)e.ActualWidth / 2, (float)e.ActualHeight / 2, 0);

    private CompositionEasingFunction OutQuint => _c!.CreateCubicBezierEasingFunction(new Vector2(0.22f, 1f), new Vector2(0.36f, 1f));
    private CompositionEasingFunction OutCubic => _c!.CreateCubicBezierEasingFunction(new Vector2(0.33f, 1f), new Vector2(0.68f, 1f));
    private CompositionEasingFunction InOut => _c!.CreateCubicBezierEasingFunction(new Vector2(0.65f, 0f), new Vector2(0.35f, 1f));
    /// <summary>Settles with a small, single overshoot (about 4 %): life without wobble.</summary>
    private CompositionEasingFunction Settle => _c!.CreateCubicBezierEasingFunction(new Vector2(0.34f, 1.36f), new Vector2(0.64f, 1f));

    private void Begin()
    {
        if (_finished) return;
        _c = ElementCompositionPreview.GetElementVisual(this).Compositor;
        _stage = V(Stage); _pixel = V(Pixel); _flash = V(Flash); _halo = V(Halo); _body = V(Body); _star = V(Star);
        _underline = V(Underline); _backdrop = V(Backdrop); _hint = V(SkipHint); _letters = V(Letters);
        _bars = new[] { V(BarR), V(BarG), V(BarB) };
        _chars = new[] { V(L0), V(L1), V(L2), V(L3), V(L4) };

        _pixel.CenterPoint = Center(Pixel);
        _flash.CenterPoint = Center(Flash);
        _halo.CenterPoint = Center(Halo);
        _body.CenterPoint = Center(Body);
        _star.CenterPoint = new Vector3((float)Star.ActualWidth * StarCenter.X, (float)Star.ActualHeight * StarCenter.Y, 0);
        _underline.CenterPoint = Center(Underline);
        foreach (var (bar, el) in _bars.Zip(new FrameworkElement[] { BarR, BarG, BarB })) bar.CenterPoint = Center(el);

        // Starting state: everything dark.
        _pixel.Opacity = 0; _pixel.Scale = new Vector3(0.3f, 0.3f, 1);
        foreach (var b in _bars) { b.Opacity = 0; b.Scale = new Vector3(1, 0.005f, 1); }
        _flash.Opacity = 0; _halo.Opacity = 0;
        _body.Opacity = 0; _body.Scale = new Vector3(0.92f, 0.92f, 1);
        _star.Opacity = 0; _star.Scale = new Vector3(0.3f, 0.3f, 1); _star.RotationAngleInDegrees = -90;
        foreach (var ch in _chars) { ch.Opacity = 0; ch.Properties.InsertVector3("Translation", new Vector3(0, 16, 0)); }
        _underline.Opacity = 0; _underline.Scale = new Vector3(0, 1, 1);
        _hint.Opacity = 0;

        var batch = _c.CreateScopedBatch(CompositionBatchTypes.Animation);

        // Power and scan (0.1–0.8): one pixel lights, then stretches into a 2 px line as wide as the picture.
        float lineX = (float)Bars.Width / 6f;
        Track3(_pixel, "Scale", 0.75f, (0.10f, new Vector3(0.3f, 0.3f, 1), null), (0.35f, Vector3.One, OutQuint),
            (0.40f, Vector3.One, null), (0.75f, new Vector3(lineX, 0.34f, 1), InOut));
        Track(_pixel, "Opacity", 1.00f, (0.10f, 0, null), (0.26f, 1, OutCubic), (0.80f, 1, null), (1.00f, 0, OutCubic));

        // Picture and mix (0.7–1.65): the bars open from the line one after another, then fold into the middle.
        float step = (float)((Bars.Width - 12) / 3 + 6);
        float[] fold = { step, 0, -step };
        for (int i = 0; i < 3; i++)
        {
            float open = 0.70f + i * 0.06f;
            Track3(_bars[i], "Scale", 1.63f, (open, new Vector3(1, 0.005f, 1), null), (open + 0.42f, Vector3.One, OutQuint),
                (1.25f, Vector3.One, null), (1.63f, new Vector3(0.06f, 0.5f, 1), InOut));
            Track(_bars[i], "Opacity", 1.63f, (open, 0, null), (open + 0.10f, 0.85f, OutCubic), (1.42f, 0.85f, null), (1.63f, 0, OutCubic));
            if (fold[i] != 0)
                Track3(_bars[i], "Translation", 1.63f, (1.25f, Vector3.Zero, null), (1.63f, new Vector3(fold[i], 0, 0), InOut));
        }
        Track(_flash, "Opacity", 2.0f, (1.40f, 0, null), (1.58f, 0.85f, OutCubic), (2.0f, 0, OutCubic));
        Run3(_flash, "Scale", new Vector3(0.35f, 0.35f, 1), new Vector3(1.15f, 1.15f, 1), 1.40f, 0.6f, OutQuint);

        // Mark (1.5–2.3): the eye forms out of the light, then its star turns in.
        Run(_body, "Opacity", 0, 1, 1.52f, 0.45f, OutCubic);
        Run3(_body, "Scale", new Vector3(0.92f, 0.92f, 1), Vector3.One, 1.52f, 0.62f, Settle);
        Run(_star, "Opacity", 0, 1, 1.74f, 0.40f, OutCubic);
        Run3(_star, "Scale", new Vector3(0.3f, 0.3f, 1), Vector3.One, 1.74f, 0.60f, OutQuint);
        Run(_star, "RotationAngleInDegrees", -90, 0, 1.74f, 0.60f, OutQuint);
        Track(_halo, "Opacity", 2.65f, (1.80f, 0, null), (2.20f, 0.5f, OutCubic), (2.65f, 0.32f, InOut));
        Run3(_halo, "Scale", new Vector3(0.6f, 0.6f, 1), Vector3.One, 1.80f, 0.7f, OutQuint);

        // Name (2.0–2.85): one letter at a time, each rising into place, then the spectrum line draws out from the middle.
        for (int i = 0; i < _chars.Length; i++)
        {
            float at = 2.00f + i * 0.06f;
            Run(_chars[i], "Opacity", 0, 1, at, 0.30f, OutCubic);
            Run3(_chars[i], "Translation", new Vector3(0, 16, 0), Vector3.Zero, at, 0.50f, Settle);
        }
        Run(_underline, "Opacity", 0, 0.9f, 2.35f, 0.30f, OutCubic);
        Run3(_underline, "Scale", new Vector3(0, 1, 1), Vector3.One, 2.35f, 0.50f, OutQuint);
        Run(_hint, "Opacity", 0, 0.55f, 0.60f, 0.60f, OutCubic);

        batch.End();
        batch.Completed += (_, _) => DispatcherQueue.TryEnqueue(OnFormed);

        // Skipped before the first frame: show the finished logo instead of playing it.
        if (_formed) { JumpToFormed(); if (_backendReady) StartHandoff(quick: true); }

        // Lift the curtain two UI frames later (the animations are live in the compositor by then), and report
        // Started two frames after that, when the first real frame is on screen. The intro opens with 0.1 s of darkness.
        int frames = 0;
        void OnRendering(object? s, object a)
        {
            frames++;
            if (frames == 2) Curtain.Opacity = 1;
            if (frames < 4) return;
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering;
            Started?.Invoke(this, EventArgs.Empty);
        }
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnRendering;
    }

    private void Run(CompositionObject target, string property, float from, float to, float delay, float duration, CompositionEasingFunction ease)
    {
        var a = _c!.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(0, from);
        a.InsertKeyFrame(1, to, ease);
        a.DelayTime = TimeSpan.FromSeconds(delay);
        a.Duration = TimeSpan.FromSeconds(duration);
        a.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        target.StartAnimation(property, a);
    }

    private void Run3(CompositionObject target, string property, Vector3 from, Vector3 to, float delay, float duration, CompositionEasingFunction ease)
    {
        var a = _c!.CreateVector3KeyFrameAnimation();
        a.InsertKeyFrame(0, from);
        a.InsertKeyFrame(1, to, ease);
        a.DelayTime = TimeSpan.FromSeconds(delay);
        a.Duration = TimeSpan.FromSeconds(duration);
        a.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        target.StartAnimation(property, a);
    }

    /// <summary>One animation from t=0 holding several (time, value) keys; the value before the first key is 0.</summary>
    private void Track(CompositionObject target, string property, float total, params (float t, float v, CompositionEasingFunction? ease)[] keys)
    {
        var a = _c!.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(0, 0);
        foreach (var (t, v, ease) in keys)
        {
            if (ease is null) a.InsertKeyFrame(t / total, v);
            else a.InsertKeyFrame(t / total, v, ease);
        }
        a.Duration = TimeSpan.FromSeconds(total);
        target.StartAnimation(property, a);
    }

    /// <summary>Vector version of <see cref="Track"/>; the value before the first key is that key's value.</summary>
    private void Track3(CompositionObject target, string property, float total, params (float t, Vector3 v, CompositionEasingFunction? ease)[] keys)
    {
        var a = _c!.CreateVector3KeyFrameAnimation();
        a.InsertKeyFrame(0, keys[0].v);
        foreach (var (t, v, ease) in keys)
        {
            if (ease is null) a.InsertKeyFrame(t / total, v);
            else a.InsertKeyFrame(t / total, v, ease);
        }
        a.Duration = TimeSpan.FromSeconds(total);
        target.StartAnimation(property, a);
    }

    private void OnFormed()
    {
        if (_finished || _formed) return;
        _formed = true;
        if (_backendReady) StartHandoff();
        else Breathe();
    }

    /// <summary>The app is still loading: the star's glow breathes slowly (one looping compositor animation).</summary>
    private void Breathe()
    {
        if (_c is null || _halo is null) return;
        var ease = _c.CreateCubicBezierEasingFunction(new Vector2(0.45f, 0f), new Vector2(0.55f, 1f));
        var a = _c.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(0, 0.32f);
        a.InsertKeyFrame(0.5f, 0.5f, ease);
        a.InsertKeyFrame(1, 0.32f, ease);
        a.Duration = TimeSpan.FromSeconds(2.4);
        a.IterationBehavior = AnimationIterationBehavior.Forever;
        _halo.StartAnimation("Opacity", a);
    }

    /// <summary>Called by the window once the app has finished initializing.</summary>
    public void BackendReady()
    {
        _backendReady = true;
        if (_formed) StartHandoff();
    }

    /// <summary>Click or key: jump to the finished logo, or hand off straight away if the app is ready.</summary>
    public void Skip()
    {
        if (_finished || _handingOff) return;
        if (!_formed) JumpToFormed();
        if (_backendReady) StartHandoff(quick: true);
    }

    private void JumpToFormed()
    {
        _formed = true;
        if (_c is null) return; // not started yet: nothing to jump
        var props = new List<(CompositionObject?, string)>
        {
            (_pixel, "Opacity"), (_pixel, "Scale"), (_flash, "Opacity"), (_flash, "Scale"), (_halo, "Opacity"), (_halo, "Scale"),
            (_body, "Opacity"), (_body, "Scale"), (_star, "Opacity"), (_star, "Scale"), (_star, "RotationAngleInDegrees"),
            (_underline, "Opacity"), (_underline, "Scale"),
        };
        foreach (var b in _bars) { props.Add((b, "Opacity")); props.Add((b, "Scale")); props.Add((b, "Translation")); }
        foreach (var ch in _chars) { props.Add((ch, "Opacity")); props.Add((ch, "Translation")); }
        foreach (var (v, p) in props) v?.StopAnimation(p);

        _pixel!.Opacity = 0; _flash!.Opacity = 0;
        foreach (var b in _bars) b.Opacity = 0;
        _body!.Opacity = 1; _body.Scale = Vector3.One;
        _star!.Opacity = 1; _star.Scale = Vector3.One; _star.RotationAngleInDegrees = 0;
        _halo!.Opacity = 0.32f; _halo.Scale = Vector3.One;
        foreach (var ch in _chars) { ch.Opacity = 1; ch.Properties.InsertVector3("Translation", Vector3.Zero); }
        _underline!.Opacity = 0.9f; _underline.Scale = Vector3.One;
        if (!_backendReady) Breathe();
    }

    private void StartHandoff(bool quick = false)
    {
        if (_handingOff || _finished) return;
        _handingOff = true;
        HandoffStarting?.Invoke(this, EventArgs.Empty);
        if (_c is null || _stage is null) { Finish(); return; }

        float dur = quick ? 0.35f : HandoffSeconds;
        var inOut = InOut;
        var outCubic = OutCubic;

        // Fly the mark onto the sidebar's mark: same brand, now in its place in the app.
        var mark = Body.TransformToVisual(Stage).TransformPoint(new global::Windows.Foundation.Point(Body.ActualWidth / 2, Body.ActualHeight / 2));
        var markOnScreen = Body.TransformToVisual(this).TransformPoint(new global::Windows.Foundation.Point(Body.ActualWidth / 2, Body.ActualHeight / 2));
        var target = HandoffTarget?.Invoke();
        float scale = target is { Width: > 0 } t && Body.ActualWidth > 0 ? (float)(t.Width / Body.ActualWidth) : 0.08f;
        var to = target is { } r
            ? new global::Windows.Foundation.Point(r.X + r.Width / 2, r.Y + r.Height / 2)
            : new global::Windows.Foundation.Point(ActualWidth / 2, ActualHeight / 2);
        _stage.CenterPoint = new Vector3((float)mark.X, (float)mark.Y, 0);
        var delta = new Vector3((float)(to.X - markOnScreen.X), (float)(to.Y - markOnScreen.Y), 0);

        var batch = _c.CreateScopedBatch(CompositionBatchTypes.Animation);
        var move = _c.CreateVector3KeyFrameAnimation();
        move.InsertKeyFrame(1, delta, inOut);
        move.Duration = TimeSpan.FromSeconds(dur);
        _stage.StartAnimation("Translation", move);
        Run3(_stage, "Scale", Vector3.One, new Vector3(scale, scale, 1), 0, dur, inOut);
        // The name and the line leave first; the mark fades only as it lands on the real one.
        Run(_letters!, "Opacity", 1, 0, 0, dur * 0.35f, outCubic);
        Run(_underline!, "Opacity", _underline!.Opacity, 0, 0, dur * 0.3f, outCubic);
        Run(_stage, "Opacity", 1, 0, dur * 0.6f, dur * 0.4f, outCubic);
        Run(_backdrop!, "Opacity", 1, 0, dur * 0.1f, dur * 0.85f, inOut);
        Run(_hint!, "Opacity", _hint!.Opacity, 0, 0, 0.2f, outCubic);
        _halo?.StopAnimation("Opacity");
        batch.End();
        batch.Completed += (_, _) => DispatcherQueue.TryEnqueue(Finish);
        // The control's own background is the backdrop now; let the fading Backdrop visual show the app through.
        Root.Background = null;
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        Curtain.Opacity = 1;
        Visibility = Visibility.Collapsed;
        Finished?.Invoke(this, EventArgs.Empty);
    }
}
