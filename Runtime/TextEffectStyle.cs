using System;
using System.Collections.Generic;
using RiseOn.Transition;
using RiseOn.Core;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;

namespace RiseOn.TextEffect {
    public sealed class TextEffectFontAttribute : PropertyAttribute { }

    /// <summary>An optional text-effects hook. State belongs to the displayed TMP object, not a shared style.<br/>
    /// Apply receives normalized lifetime progress; Reset releases any per-object state before pooling.</summary>
    public interface ITextEffect {
        void Apply(TMP_Text text, float progress);
        void Reset(TMP_Text text);
    }

    /// <summary>Whole-text appearance, motion and transitions. Durations belong to this element, not transition entries.</summary>
    [Serializable]
    public class TextEffectStyle {
        /// <summary>Optional sole writer for the cleaned logical text. Restore logical UTF-16 indices in
        /// OnPreRenderText before returning control to glyph effects. The returned lease owns cleanup.</summary>
        [NonSerialized] public Func<TMP_Text, string, IDisposable> present;
        [TextEffectFont] public TMP_FontAsset font;
        [MinValue(1)] public float fontSize = 32;
        public Color color = Color.white;
        public Material fontMaterial;
        public bool useGradient;
        [ShowIf(nameof(useGradient))] public VertexGradient gradient = new(Color.white);
        [MinValue(0)] public float showDuration = .15f;
        [MinValue(0)] public float holdDuration = .5f;
        [MinValue(0)] public float hideDuration = .2f;
        public SuppliedTransition<CanvasGroup> show = new();
        public SuppliedTransition<CanvasGroup> hold = new();
        public SuppliedTransition<CanvasGroup> hide = new();
        public Vector2 offset = new(0, 60);
        [ShowIf(nameof(HasMotion))] public AnimationCurve motion = AnimationCurve.Linear(0, 0, 1, 1);
        [SerializeReference, SectionList] public List<ITextEffect> effects = new();
        protected bool HasMotion => offset != Vector2.zero;

        public void Validate() {
            if (font == null && (TMP_Settings.instance == null || TMP_Settings.defaultFontAsset == null))
                throw new InvalidOperationException("Assign a font or import TMP Essential Resources.");
            Check(showDuration);
            Check(holdDuration);
            Check(hideDuration);
            static void Check(float value) {
                if (!float.IsFinite(value) || value < 0)
                    throw new ArgumentOutOfRangeException(nameof(value), "Durations must be finite and nonnegative.");
            }
        }
    }
}