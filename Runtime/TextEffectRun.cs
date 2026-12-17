using System;
using RiseOn.Transition;
using TMPro;
using UnityEngine;

namespace RiseOn.TextEffect {
    /// <summary>One presentation on a caller-owned label. Dispose before reusing the target.</summary>
    public sealed class TextEffectRun : IDisposable {
        private readonly TMP_Text text;
        private readonly TextEffectStyle style;
        private readonly CanvasGroup[] targets;
        private IDisposable presentation;
        private TextEffectPlayer glyphs;
        private TransitionRun transition;
        private int phase;
        private float phaseTime;
        private double age;
        private bool disposed;
        private bool completed;
        public Vector2 Offset { get; private set; }

        public TextEffectRun(TMP_Text text, CanvasGroup group, string message, TextEffectStyle style) {
            if (!text || !group) throw new ArgumentException("A live label and CanvasGroup are required.");
            this.style = style ?? throw new ArgumentNullException(nameof(style));
            style.Validate();
            this.text = text;
            targets = new[] { group };
            try {
                text.font = style.font != null ? style.font : TMP_Settings.defaultFontAsset;
                text.fontSize = Mathf.Max(1, style.fontSize);
                text.fontSharedMaterial = style.fontMaterial != null ? style.fontMaterial : text.font.material;
                text.color = style.color;
                text.enableVertexGradient = style.useGradient;
                text.colorGradient = style.gradient;
                message ??= string.Empty;
                var parsed = message.IndexOf('<') >= 0 ? EffectMarkup.Parse(message) : null;
                var logical = parsed?.Text ?? message;
                if (style.present == null) text.text = logical;
                else {
                    presentation = style.present(text, logical) ?? throw new InvalidOperationException("A text presenter must return a lease.");
                    if (!string.Equals(text.text, logical, StringComparison.Ordinal))
                        throw new InvalidOperationException("A presenter must retain logical text and shape through the TMP preprocessor.");
                }
                if (parsed != null && parsed.Spans.Length > 0) glyphs = new TextEffectPlayer(text, parsed);
                Offset = style.offset * (style.motion?.Evaluate(0) ?? 0);
                Begin(0);
            } catch { Dispose(); throw; }
        }

        private float Duration => phase switch { 0 => style.showDuration, 1 => style.holdDuration, _ => style.hideDuration };

        private void Begin(int index) {
            transition?.Dispose();
            transition = null;
            phase = index;
            phaseTime = 0;
            var field = index switch { 0 => style.show, 1 => style.hold, _ => style.hide };
            if (field == null || field.Source == TransitionSource.Asset && field.Asset == null) return;
            transition = field.Begin(targets);
            transition.Apply(index == 2 ? 1 : 0);
        }

        public void Hide() {
            if (!disposed && phase != 2) Begin(2);
        }

        /// <summary>Returns true when playback ends. Unused time belongs to the caller.</summary>
        public bool Advance(float delta, out float remaining) {
            if (!float.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
            remaining = delta;
            if (disposed || completed || !text || !targets[0]) return true;
            while (!disposed) {
                var duration = Duration;
                var step = Mathf.Min(remaining, Mathf.Max(0, duration - phaseTime));
                phaseTime += step;
                remaining -= step;
                age += step;
                var t = duration <= 0 ? 1 : Mathf.Clamp01(phaseTime / duration);
                transition?.Apply(phase == 2 ? 1 - t : t);
                if (disposed || phaseTime < duration) break;
                if (phase == 2) { completed = true; break; }
                Begin(phase + 1);
                if (remaining <= 0 && Duration > 0) break;
            }
            if (disposed) return true;
            var total = (double)style.showDuration + style.holdDuration + style.hideDuration;
            var progress = completed || total <= 0 ? 1 : Mathf.Clamp01((float)(age / total));
            Offset = style.offset * (style.motion?.Evaluate(progress) ?? progress);
            glyphs?.Apply(progress);
            var effects = style.effects;
            if (effects != null) for (var i = 0; !disposed && i < effects.Count; i++)
                effects[i]?.Apply(text, progress);
            return disposed || completed;
        }

        public void Dispose() {
            if (disposed) return;
            disposed = true;
            try { transition?.Dispose(); } catch (Exception ex) { Debug.LogException(ex); }
            try { glyphs?.Dispose(); } catch (Exception ex) { Debug.LogException(ex); }
            try { presentation?.Dispose(); } catch (Exception ex) { Debug.LogException(ex); }
            presentation = null;
            if (style.effects == null) return;
            foreach (var effect in style.effects) {
                try { effect?.Reset(text); } catch (Exception ex) { Debug.LogException(ex); }
            }
        }
    }
}