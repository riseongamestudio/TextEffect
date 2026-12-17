using System;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using RiseOn.Transition;

namespace RiseOn.TextEffect.Tests
{
    public sealed class TextEffectRunTests
    {
        private GameObject owner;
        private GameObject canvas;
        private TextMeshProUGUI label;
        private CanvasGroup group;
        private TMP_FontAsset font;

        [SetUp]
        public void SetUp()
        {
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            Assert.That(font, Is.Not.Null, "Import TMP Essential Resources in the integration host.");

            canvas = new GameObject("TextEffectRun Canvas", typeof(RectTransform), typeof(Canvas));
            owner = new GameObject("TextEffectRun Label", typeof(RectTransform), typeof(CanvasRenderer));
            owner.transform.SetParent(canvas.transform, false);
            label = owner.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = 32;
            label.rectTransform.sizeDelta = new Vector2(600, 200);
            group = owner.AddComponent<CanvasGroup>();
        }

        [TearDown]
        public void TearDown()
        {
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            if (canvas != null) UnityEngine.Object.DestroyImmediate(canvas);
        }

        [Test]
        public void CompletingAdvanceEvaluatesTerminalMotionAndEffectsOnce()
        {
            var probe = new ProbeEffect();
            var style = Style(.2f, .5f, .3f);
            style.offset = new Vector2(0, 60);
            style.effects.Add(probe);
            using var run = NewRun("terminal", style);
            run.Advance(.5f, out _);
            Assert.That(run.Advance(1, out var remaining), Is.True);
            Assert.That(remaining, Is.EqualTo(.5f).Within(.0001f));
            Assert.That(probe.LastProgress, Is.EqualTo(1).Within(.0001f));
            Assert.That(run.Offset.y, Is.EqualTo(60).Within(.0001f));
            var applies = probe.ApplyCount;
            Assert.That(run.Advance(.2f, out remaining), Is.True);
            Assert.That(remaining, Is.EqualTo(.2f));
            Assert.That(probe.ApplyCount, Is.EqualTo(applies));
        }

        [Test]
        public void ZeroDurationEvaluatesTerminalStateWithoutConsumingTime()
        {
            var probe = new ProbeEffect();
            var style = Style(0, 0, 0);
            style.effects.Add(probe);
            using var run = NewRun("instant", style);
            Assert.That(run.Advance(.4f, out var remaining), Is.True);
            Assert.That(remaining, Is.EqualTo(.4f));
            Assert.That(probe.ApplyCount, Is.EqualTo(1));
            Assert.That(probe.LastProgress, Is.EqualTo(1));
        }

        [Test]
        public void TerminalProgressIsExactlyOneAcrossClockBoundaries()
        {
            var probe = new ProbeEffect();
            using (var run = NewRun("large delta", Style(.2f, .5f, .3f), probe))
            {
                Assert.That(run.Advance(16777216f, out _), Is.True);
                Assert.That(probe.LastProgress, Is.EqualTo(1f));
                Assert.That(run.Offset.y, Is.EqualTo(60f));
            }
            probe = new ProbeEffect();
            using (var run = NewRun("small ticks", Style(.17f, .31f, .23f), probe))
            {
                var done = false;
                for (var i = 0; i < 100 && !done; i++) done = run.Advance(.016f, out _);
                Assert.That(done, Is.True);
                Assert.That(probe.LastProgress, Is.EqualTo(1f));
            }
            probe = new ProbeEffect();
            using (var run = NewRun("early Hide", Style(.25f, 1f, .25f), probe))
            {
                run.Advance(.1f, out _);
                run.Hide();
                Assert.That(run.Advance(.3f, out var unused), Is.True);
                Assert.That(unused, Is.EqualTo(.05f).Within(.0001f));
                Assert.That(probe.LastProgress, Is.EqualTo(1f));
            }
        }

        [Test]
        public void FiniteDurationsDoNotOverflowNormalizedClock()
        {
            var probe = new ProbeEffect();
            using var run = NewRun("large durations", Style(2e38f, 2e38f, 2e38f), probe);
            Assert.That(run.Advance(1e38f, out _), Is.False);
            Assert.That(probe.LastProgress, Is.EqualTo(1f / 6f).Within(.0001f));
        }

        [Test]
        public void AdvanceHonorsShowHoldAndHideClock()
        {
            var probe = new ProbeEffect();
            var style = Style(.25f, .5f, .25f);
            style.effects.Add(probe);

            using var run = NewRun("clock", style);
            Assert.That(run.Advance(.1f, out var remainder), Is.False);
            Assert.That(remainder, Is.EqualTo(0).Within(.0001f));
            Assert.That(probe.LastProgress, Is.EqualTo(.1f).Within(.0001f));

            // Finish show; the following time is consumed by hold.
            Assert.That(run.Advance(.15f, out remainder), Is.False);
            Assert.That(probe.LastProgress, Is.EqualTo(.25f).Within(.0001f));
            Assert.That(run.Advance(.25f, out remainder), Is.False);
            Assert.That(probe.LastProgress, Is.EqualTo(.5f).Within(.0001f));

            run.Hide();
            Assert.That(run.Advance(.1f, out remainder), Is.False);
            Assert.That(probe.LastProgress, Is.EqualTo(.6f).Within(.0001f));
            Assert.That(run.Advance(.15f, out remainder), Is.True);
            Assert.That(remainder, Is.EqualTo(0).Within(.0001f));
        }

        [Test]
        public void OffsetFollowsNormalizedLifetimeMotion()
        {
            var style = Style(0, 1, 0);
            style.offset = new Vector2(20, -10);
            style.motion = AnimationCurve.Linear(0, 0, 1, 1);

            using var run = NewRun("offset", style);
            Assert.That(run.Offset, Is.EqualTo(Vector2.zero));
            run.Advance(.25f, out _);
            Assert.That(run.Offset.x, Is.EqualTo(5).Within(.0001f));
            Assert.That(run.Offset.y, Is.EqualTo(-2.5f).Within(.0001f));
            run.Advance(.5f, out _);
            Assert.That(run.Offset.x, Is.EqualTo(15).Within(.0001f));
            Assert.That(run.Offset.y, Is.EqualTo(-7.5f).Within(.0001f));
        }

        [Test]
        public void HideIsIdempotentAndDisposeResetsCustomEffects()
        {
            var first = new ProbeEffect();
            var style = Style(0, 1, .2f);
            style.effects.Add(first);
            using (var run = NewRun("first", style))
            {
                run.Advance(.2f, out _);
                run.Hide();
                run.Hide();
                run.Advance(.1f, out _);
                run.Dispose();
                run.Dispose();
            }
            Assert.That(first.ApplyCount, Is.GreaterThan(0));
            Assert.That(first.ResetCount, Is.EqualTo(1));

            // A pooled label can immediately be owned by a fresh run.
            var second = new ProbeEffect();
            label.text = "second";
            using var reused = NewRun("second", Style(0, 1, 0), second);
            reused.Advance(0, out _);
            Assert.That(second.ApplyCount, Is.GreaterThan(0));
            Assert.That(second.ResetCount, Is.Zero);
        }

        [Test]
        public void CustomEffectsReceiveProgressAndResetTheDisplayedObject()
        {
            var probe = new ProbeEffect();
            var style = Style(0, 1, 0);
            style.effects.Add(probe);

            using (var run = NewRun("custom", style))
            {
                run.Advance(.4f, out _);
                Assert.That(probe.LastText, Is.SameAs(label));
                Assert.That(probe.LastProgress, Is.EqualTo(.4f).Within(.0001f));
            }
            Assert.That(probe.ResetCount, Is.EqualTo(1));
            Assert.That(probe.ResetText, Is.SameAs(label));
        }

        private TextEffectRun NewRun(string message, TextEffectStyle style, ProbeEffect extra = null)
        {
            if (extra != null) style.effects.Add(extra);
            label.text = message;
            return new TextEffectRun(label, group, message, style);
        }

        private TextEffectStyle Style(float show, float hold, float hide)
        {
            return new TextEffectStyle
            {
                font = font,
                fontSize = 32,
                showDuration = show,
                holdDuration = hold,
                hideDuration = hide,
                motion = AnimationCurve.Linear(0, 0, 1, 1),
                show = EmptyTransition(),
                hold = EmptyTransition(),
                hide = EmptyTransition()
            };
        }

        private static SuppliedTransition<CanvasGroup> EmptyTransition()
        {
            return new SuppliedTransition<CanvasGroup> { Source = TransitionSource.Custom };
        }

        private sealed class ProbeEffect : ITextEffect
        {
            public int ApplyCount { get; private set; }
            public int ResetCount { get; private set; }
            public float LastProgress { get; private set; }
            public TMP_Text LastText { get; private set; }
            public TMP_Text ResetText { get; private set; }

            public void Apply(TMP_Text text, float progress)
            {
                LastText = text;
                LastProgress = progress;
                ApplyCount++;
            }

            public void Reset(TMP_Text text)
            {
                ResetText = text;
                ResetCount++;
            }
        }
    }
}