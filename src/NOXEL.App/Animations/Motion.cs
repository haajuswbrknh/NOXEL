// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using System.Numerics;
using System.Runtime.CompilerServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Noxel.App.Services;
using Noxel.Core.Infrastructure;

namespace Noxel.App.Animations;

/// <summary>
/// NOXEL's animation system. Every effect is a short Composition animation (runs on the compositor thread,
/// no per-frame UI-thread work, nothing left running when idle) and every one checks the user's settings,
/// so turning animations off makes all of them instant.
/// </summary>
public static class Motion
{
    // ---------------- tokens ----------------
    // One timing scale for the whole app, shared with the "Awakening" intro (same curves, shorter durations).
    public static readonly TimeSpan Hover = TimeSpan.FromMilliseconds(140);      // hover lift
    public static readonly TimeSpan Press = TimeSpan.FromMilliseconds(100);      // press squeeze
    public static readonly TimeSpan PopTime = TimeSpan.FromMilliseconds(220);        // favourite star
    public static readonly TimeSpan Dialog = TimeSpan.FromMilliseconds(220);     // notices in / out
    public static readonly TimeSpan PageExit = TimeSpan.FromMilliseconds(120);   // outgoing page fades under the new one
    public static readonly TimeSpan Page = TimeSpan.FromMilliseconds(240);       // incoming page
    public static readonly TimeSpan Theme = TimeSpan.FromMilliseconds(300);      // theme / material cross-fade

    /// <summary>
    /// Easing, identical to the intro's: quintic-like ease-out for entrances and hover, cubic ease-out for fades,
    /// symmetric cubic ease-in-out for value changes and hand-offs. No overshoot anywhere.
    /// </summary>
    private static readonly Vector2 OutA = new(0.22f, 1f), OutB = new(0.36f, 1f);
    private static readonly Vector2 FadeA = new(0.33f, 1f), FadeB = new(0.68f, 1f);
    private static readonly Vector2 InOutA = new(0.65f, 0f), InOutB = new(0.35f, 1f);

    public static bool Enabled => App.Controller is not null && ThemeService.AnimationsAllowed(App.Settings);
    public static bool MotionBlur => Enabled && App.Settings.MotionBlur;

    private static Visual V(UIElement e)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(e, true);
        return ElementCompositionPreview.GetElementVisual(e);
    }

    private static CompositionEasingFunction EaseOut(Compositor c) => c.CreateCubicBezierEasingFunction(OutA, OutB);
    private static CompositionEasingFunction EaseFade(Compositor c) => c.CreateCubicBezierEasingFunction(FadeA, FadeB);
    public static CompositionEasingFunction EaseInOut(Compositor c) => c.CreateCubicBezierEasingFunction(InOutA, InOutB);

    private static void AnimateTranslation(Visual v, Vector3 to, TimeSpan d, Vector3? from = null, TimeSpan? delay = null)
    {
        var c = v.Compositor;
        var a = c.CreateVector3KeyFrameAnimation();
        if (from is { } f) a.InsertKeyFrame(0f, f);
        a.InsertKeyFrame(1f, to, EaseOut(c));
        a.Duration = d;
        Delay(a, delay);
        a.Target = "Translation";
        v.StartAnimation("Translation", a);
    }

    private static void AnimateScalar(Visual v, string prop, float to, TimeSpan d, float? from = null, CompositionEasingFunction? ease = null, TimeSpan? delay = null)
    {
        var c = v.Compositor;
        var a = c.CreateScalarKeyFrameAnimation();
        if (from is { } f) a.InsertKeyFrame(0f, f);
        a.InsertKeyFrame(1f, to, ease ?? EaseOut(c));
        a.Duration = d;
        Delay(a, delay);
        v.StartAnimation(prop, a);
    }

    /// <summary>Holds the first key frame during the delay, so a waiting element doesn't flash at its final value.</summary>
    private static void Delay(KeyFrameAnimation a, TimeSpan? delay)
    {
        if (delay is not { } d || d <= TimeSpan.Zero) return;
        a.DelayTime = d;
        a.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
    }

    // ---------------- page transitions ----------------

    /// <summary>
    /// New page: short fade with a gentle 10 px rise, and the page's sections (children of its "PagePanel") follow
    /// one after another. With motion blur, a fading motion trail follows it.
    /// </summary>
    public static void PageEnter(FrameworkElement page, UIElement? trailHost)
    {
        var v = V(page);
        var sections = page.FindName("PagePanel") as Panel;
        if (!Enabled)
        {
            v.StopAnimation("Opacity"); v.StopAnimation("Translation");
            v.Opacity = 1; v.Properties.InsertVector3("Translation", Vector3.Zero);
            if (sections is not null) foreach (var s in sections.Children) Settle(s);
            return;
        }
        AnimateScalar(v, "Opacity", 1f, Page, from: 0f, ease: EaseFade(v.Compositor));
        AnimateTranslation(v, Vector3.Zero, Page, from: new Vector3(0, 10, 0));
        if (sections is not null) StaggerSections(sections);
        if (MotionBlur && trailHost is not null) MotionTrail.Play(page, trailHost, new Vector3(0, 10, 0), Page);
    }

    /// <summary>Fades and lifts a panel's visible children one after another (no overshoot, within the entrance budget).</summary>
    private static void StaggerSections(Panel panel)
    {
        var index = 0;
        var length = TimeSpan.FromMilliseconds(MotionTiming.SectionMs);
        foreach (var child in panel.Children)
        {
            if (child.Visibility != Visibility.Visible) continue;
            if (index >= MotionTiming.MaxStaggeredSections) { Settle(child); continue; }
            var sv = V(child);
            var delay = TimeSpan.FromMilliseconds(MotionTiming.SectionDelayMs(index++));
            AnimateScalar(sv, "Opacity", 1f, length, from: 0f, ease: EaseFade(sv.Compositor), delay: delay);
            AnimateTranslation(sv, Vector3.Zero, length, from: new Vector3(0, MotionTiming.SectionRisePx, 0), delay: delay);
        }
    }

    private static void Settle(UIElement element)
    {
        var visual = V(element);
        visual.StopAnimation("Opacity"); visual.StopAnimation("Translation");
        visual.Opacity = 1f; visual.Properties.InsertVector3("Translation", Vector3.Zero);
    }

    /// <summary>
    /// Fades a still image of the outgoing content away (the page itself is already gone from the Frame), so pages
    /// cross-fade instead of cutting. <paramref name="done"/> runs when it has finished or was replaced.
    /// </summary>
    public static void FadeAway(UIElement snapshot, TimeSpan duration, Action done)
    {
        var v = V(snapshot);
        if (!Enabled) { v.Opacity = 0; done(); return; }
        var c = v.Compositor;
        var batch = c.CreateScopedBatch(CompositionBatchTypes.Animation);
        AnimateScalar(v, "Opacity", 0f, duration, from: 1f, ease: EaseFade(c));
        batch.End();
        batch.Completed += (_, _) => done();
    }

    // ---------------- notices ----------------

    public static void Appear(UIElement e, float fromY = 10)
    {
        if (!Enabled) return;
        var v = V(e);
        AnimateScalar(v, "Opacity", 1f, Dialog, from: 0f, ease: EaseFade(v.Compositor));
        AnimateTranslation(v, Vector3.Zero, Dialog, from: new Vector3(0, fromY, 0));
    }

    public static void Disappear(UIElement e, Action done)
    {
        if (!Enabled) { done(); return; }
        var v = V(e);
        var c = v.Compositor;
        var batch = c.CreateScopedBatch(CompositionBatchTypes.Animation);
        AnimateScalar(v, "Opacity", 0f, PageExit, ease: EaseFade(c));
        AnimateTranslation(v, new Vector3(0, 6, 0), PageExit);
        batch.End();
        batch.Completed += (_, _) => done();
    }

    // ---------------- micro-interactions ----------------

    /// <summary>A small, restrained scale "pop" (e.g. when a favorite star is toggled): up to 112 %, no bounce.</summary>
    public static void Pop(FrameworkElement e)
    {
        if (!Enabled) return;
        var v = V(e);
        v.CenterPoint = new Vector3((float)e.ActualWidth / 2, (float)e.ActualHeight / 2, 0);
        var c = v.Compositor;
        var a = c.CreateVector3KeyFrameAnimation();
        a.InsertKeyFrame(0.35f, new Vector3(1.12f, 1.12f, 1), EaseOut(c));
        a.InsertKeyFrame(1f, Vector3.One, EaseInOut(c));
        a.Duration = PopTime;
        v.StartAnimation("Scale", a);
    }

    // Attached: Motion.HoverLift="True" lifts an element 2 px on hover and presses it slightly on click.
    public static readonly DependencyProperty HoverLiftProperty = DependencyProperty.RegisterAttached(
        "HoverLift", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnHoverLiftChanged));

    public static bool GetHoverLift(DependencyObject o) => (bool)o.GetValue(HoverLiftProperty);
    public static void SetHoverLift(DependencyObject o, bool v) => o.SetValue(HoverLiftProperty, v);

    private static readonly ConditionalWeakTable<UIElement, object> Wired = new();

    private static void OnHoverLiftChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe) return;
        if (e.NewValue is not true) { ResetInteraction(fe); return; }
        if (Wired.TryGetValue(fe, out _)) return;
        Wired.Add(fe, new object());
        // handledEventsToo: Buttons mark pointer events handled; we still want the visual response.
        fe.AddHandler(UIElement.PointerEnteredEvent, new PointerEventHandler((_, _) => Lift(fe, -2)), true);
        fe.AddHandler(UIElement.PointerExitedEvent, new PointerEventHandler((_, _) => { Lift(fe, 0); Squeeze(fe, 1f); }), true);
        fe.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler((_, _) => { Lift(fe, 0); Squeeze(fe, 1f); }), true);
        fe.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, _) => { Lift(fe, 0); Squeeze(fe, 1f); }), true);
        fe.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => Squeeze(fe, 0.975f)), true);
        fe.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, _) => Squeeze(fe, 1f)), true);
        fe.Unloaded += (_, _) => ResetInteraction(fe);
        if (fe is Control control)
            control.IsEnabledChanged += (_, _) => { if (!control.IsEnabled) ResetInteraction(control); };
    }

    /// <summary>Release transient transforms immediately when motion preferences change.</summary>
    public static void ResetInteractions()
    {
        foreach (var entry in Wired)
            if (entry.Key is FrameworkElement { IsLoaded: true }) ResetInteraction(entry.Key);
    }

    /// <summary>Undoes <see cref="Disappear"/> (opacity and offset), so a hidden element shows normally next time.</summary>
    public static void ResetVisual(UIElement element)
    {
        var visual = V(element);
        visual.StopAnimation("Opacity");
        visual.Opacity = 1f;
        ResetInteraction(element);
    }

    private static void ResetInteraction(UIElement element)
    {
        var visual = V(element);
        visual.StopAnimation("Translation");
        visual.StopAnimation("Scale");
        visual.Properties.InsertVector3("Translation", Vector3.Zero);
        visual.Scale = Vector3.One;
    }

    private static void Lift(FrameworkElement fe, float y)
    {
        if (!Enabled || !GetHoverLift(fe) || fe is Control { IsEnabled: false }) { ResetInteraction(fe); return; }
        Spring(V(fe), new Vector3(0, y, 0), SoftSpring);
    }

    private static void Squeeze(FrameworkElement fe, float s)
    {
        if (!Enabled || !GetHoverLift(fe) || fe is Control { IsEnabled: false }) { ResetInteraction(fe); return; }
        var v = V(fe);
        v.CenterPoint = new Vector3((float)fe.ActualWidth / 2, (float)fe.ActualHeight / 2, 0);
        var c = v.Compositor;
        var a = c.CreateVector3KeyFrameAnimation();
        a.InsertKeyFrame(1f, new Vector3(s, s, 1), EaseOut(c));
        a.Duration = Press;
        v.StartAnimation("Scale", a);
    }

    // ---------------- springs (rebuild, Dec 2026) ----------------
    // Springs follow the pointer naturally: an interrupted motion carries on from where it is, at its current speed.
    // Both are well damped: they settle without a visible wobble, so the interface feels smooth, never bouncy.

    /// <summary>(damping ratio, period): hover lift and small moves.</summary>
    private static readonly (float Damping, float PeriodMs) SoftSpring = (0.8f, 42f);
    /// <summary>The sidebar pill gliding between items: a touch livelier, still no overshoot you'd notice.</summary>
    private static readonly (float Damping, float PeriodMs) GlideSpring = (0.74f, 48f);

    private static void Spring(Visual v, Vector3 to, (float Damping, float PeriodMs) spring)
    {
        var a = v.Compositor.CreateSpringVector3Animation();
        a.FinalValue = to;
        a.DampingRatio = spring.Damping;
        a.Period = TimeSpan.FromMilliseconds(spring.PeriodMs);
        a.Target = "Translation";
        v.StartAnimation("Translation", a);
    }

    /// <summary>Moves an element vertically to <paramref name="y"/>: a spring when animating, otherwise at once.</summary>
    public static void Glide(UIElement e, float y, bool animate)
    {
        var v = V(e);
        if (!animate || !Enabled)
        {
            v.StopAnimation("Translation");
            v.Properties.InsertVector3("Translation", new Vector3(0, y, 0));
            return;
        }
        Spring(v, new Vector3(0, y, 0), GlideSpring);
    }

    /// <summary>
    /// The status light's glow while the look is on: a slow, soft throb (2.4 s per breath). With animations off or
    /// reduced motion it stays as a still glow; with the look off there is no glow. The compositor only draws it
    /// while the window is on screen (minimized or in the tray costs nothing).
    /// </summary>
    public static void Throb(FrameworkElement glow, bool on)
    {
        var v = V(glow);
        string state = !on ? "off" : Enabled ? "throb" : "still";
        if (glow.Tag as string == state) return;
        glow.Tag = state;
        v.StopAnimation("Opacity"); v.StopAnimation("Scale");
        v.Scale = Vector3.One;
        if (state == "off") { v.Opacity = 0; return; }
        if (state == "still") { v.Opacity = 0.55f; return; }
        var c = v.Compositor;
        v.CenterPoint = new Vector3((float)glow.Width / 2, (float)glow.Height / 2, 0);
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.45f, 0f), new Vector2(0.55f, 1f));
        var fade = c.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0.3f);
        fade.InsertKeyFrame(0.5f, 0.85f, ease);
        fade.InsertKeyFrame(1f, 0.3f, ease);
        fade.Duration = TimeSpan.FromMilliseconds(2400);
        fade.IterationBehavior = AnimationIterationBehavior.Forever;
        var grow = c.CreateVector3KeyFrameAnimation();
        grow.InsertKeyFrame(0f, new Vector3(0.75f, 0.75f, 1));
        grow.InsertKeyFrame(0.5f, new Vector3(1.15f, 1.15f, 1), ease);
        grow.InsertKeyFrame(1f, new Vector3(0.75f, 0.75f, 1), ease);
        grow.Duration = fade.Duration;
        grow.IterationBehavior = AnimationIterationBehavior.Forever;
        v.StartAnimation("Opacity", fade);
        v.StartAnimation("Scale", grow);
    }

    /// <summary>
    /// Something that just appeared (a sidebar label when it opens) fades up over 160 ms. Opacity only: nothing moves,
    /// so icons that were already showing stay perfectly still.
    /// </summary>
    public static void FadeIn(UIElement element)
    {
        if (!Enabled) return;
        var v = V(element);
        AnimateScalar(v, "Opacity", 1f, TimeSpan.FromMilliseconds(160), from: 0f, ease: EaseFade(v.Compositor));
    }

    /// <summary>After the intro (or reopening): the sidebar slides in from the left, then the page rises, a beat apart.</summary>
    public static void ShellEnter(UIElement sidebar, UIElement content)
    {
        if (!Enabled) return;
        var sv = V(sidebar);
        var len = TimeSpan.FromMilliseconds(420);
        AnimateScalar(sv, "Opacity", 1f, len, from: 0f, ease: EaseFade(sv.Compositor));
        AnimateTranslation(sv, Vector3.Zero, len, from: new Vector3(-18, 0, 0));
        var cv = V(content);
        var delay = TimeSpan.FromMilliseconds(90);
        AnimateScalar(cv, "Opacity", 1f, len, from: 0f, ease: EaseFade(cv.Compositor), delay: delay);
        AnimateTranslation(cv, Vector3.Zero, len, from: new Vector3(0, 14, 0), delay: delay);
    }

    /// <summary>Animates a window's root content in (used when switching between compact and full view).</summary>
    public static void WindowContentEnter(UIElement root)
    {
        if (!Enabled) return;
        var v = V(root);
        AnimateScalar(v, "Opacity", 1f, Page, from: 0f, ease: EaseFade(v.Compositor));
        AnimateTranslation(v, Vector3.Zero, Page, from: new Vector3(0, 8, 0));
    }
}
