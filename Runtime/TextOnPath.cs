using System.Globalization;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.Splines;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("RiseOn.TextEffect.Editor.Tests")]

namespace RiseOn.TextEffect
{
    public enum TextPathMode { Arc, Spline }

    /// <summary>Places TMP glyph clusters on a path in the label's local XY plane.</summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(TMP_Text))]
    [AddComponentMenu("RiseOn/Text Effect/Text On Path")]
    public sealed class TextOnPath : MonoBehaviour
    {
        [SerializeField] private TextPathMode mode;
        [SerializeField, ShowIf(nameof(mode), TextPathMode.Arc), Range(-1f, 1f)]
        private float curvature;
        [SerializeField, ShowIf(nameof(mode), TextPathMode.Spline)]
        private SplineContainer spline;

        private readonly TextPathGeometry geometry = new();
        private TMP_Text label;
        private Spline cachedSpline;
        private Matrix4x4 relative;
        private Rect bounds;
        private bool dirty = true;
        private bool valid;
        private bool pending;

        public TextPathMode Mode
        {
            get => mode;
            set { if (mode != value) { mode = value; Refresh(); } }
        }

        /// <summary>Signed arc height as a fraction of half the rect width. Zero keeps native layout.</summary>
        public float Curvature
        {
            get => curvature;
            set
            {
                value = float.IsFinite(value) ? Mathf.Clamp(value, -1f, 1f) : 0f;
                if (curvature == value) return;
                curvature = value;
                Refresh();
            }
        }

        /// <summary>The first curve chain in the container supplies the baseline.</summary>
        public SplineContainer Spline
        {
            get => spline;
            set { if (spline != value) { spline = value; Refresh(); } }
        }

        private void OnEnable()
        {
            if (!TryGetComponent(out label)) return;
            label.OnPreRenderText += BeginLayout;
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(FinishLayout);
            UnityEngine.Splines.Spline.Changed += SplineChanged;
            Invalidate();
        }

        private void OnDisable()
        {
            UnityEngine.Splines.Spline.Changed -= SplineChanged;
            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(FinishLayout);
            pending = false;
            if (!label) return;
            label.OnPreRenderText -= BeginLayout;
            Invalidate();
        }

        // OnValidate can run on the loading thread. All Unity work stays on the main thread.
        private void OnValidate() => dirty = true;

        private void OnRectTransformDimensionsChange() => dirty = true;

        private void SplineChanged(Spline edited, int knot, SplineModification change)
        {
            if (mode == TextPathMode.Spline && spline && edited == spline.Spline) Invalidate();
        }

        private void LateUpdate()
        {
            if (!label) return;
            if (dirty || (mode == TextPathMode.Spline && SplineMoved())) Refresh();
        }

        private bool SplineMoved() => cachedSpline != (spline ? spline.Spline : null) ||
            (spline && relative != transform.worldToLocalMatrix * spline.transform.localToWorldMatrix);

        private void Invalidate()
        {
            dirty = true;
            if (!label) return;
            label.havePropertiesChanged = true;
            label.SetVerticesDirty();
        }

        /// <summary>Regenerate from the TMP layout, including changes made without spline notifications.</summary>
        public void Refresh()
        {
            dirty = true;
            if (!isActiveAndEnabled || !label || !label.isActiveAndEnabled) return;
            Rebuild();
            label.ForceMeshUpdate();
        }

        private void Rebuild()
        {
            dirty = false;
            bounds = label.rectTransform.rect;
            if (mode == TextPathMode.Arc)
            {
                valid = curvature != 0 && geometry.BuildArc(bounds, curvature);
                return;
            }
            cachedSpline = spline ? spline.Spline : null;
            relative = spline ? transform.worldToLocalMatrix * spline.transform.localToWorldMatrix : default;
            valid = geometry.BuildSpline(spline, transform);
        }

        // TMP invokes the global change notification after *all* pre-render subscribers.
        // A localization lease may be attached after this component and reorder glyphs there.
        private void BeginLayout(TMP_TextInfo info) => pending = true;

        private void FinishLayout(Object changed)
        {
            if (!pending || changed != label) return;
            pending = false;
            if (ApplyToFreshVertices(label.textInfo))
                label.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
        }

        // TextEffectPlayer also calls this after restoring its flat snapshot on animation ticks.
        internal bool ApplyToFreshVertices(TMP_TextInfo info)
        {
            if (!isActiveAndEnabled || !label || info == null || info.characterCount == 0 || info.lineCount == 0)
                return false;
            if (dirty || bounds != label.rectTransform.rect || (mode == TextPathMode.Spline && SplineMoved()))
                Rebuild();
            if (!valid) return false;

            float firstBaseline = info.lineInfo[0].baseline;
            int clusterLine = -1, clusterIndex = -1;
            Vector2 pivot = default, point = default, tangent = default;
            for (int i = 0; i < info.characterCount; i++)
            {
                ref var glyph = ref info.characterInfo[i];
                if (!glyph.isVisible) continue;
                int lineIndex = glyph.lineNumber;
                ref var line = ref info.lineInfo[lineIndex];
                var vertices = info.meshInfo[glyph.materialReferenceIndex].vertices;
                int start = glyph.vertexIndex;
                if (lineIndex != clusterLine || (glyph.index != clusterIndex && !IsMark(glyph)))
                {
                    clusterLine = lineIndex;
                    clusterIndex = glyph.index;
                    // Preserve the original advances, margins, rich-text spacing and kerning.
                    float anchor = line.alignment switch
                    {
                        HorizontalAlignmentOptions.Right => 1f,
                        HorizontalAlignmentOptions.Center or HorizontalAlignmentOptions.Geometry => .5f,
                        _ => 0f
                    };
                    pivot = new Vector2((glyph.bottomLeft.x + glyph.topRight.x) * .5f, line.baseline);
                    float distance = pivot.x - bounds.xMin + anchor * (geometry.Length - bounds.width);
                    geometry.Evaluate(distance, out point, out tangent);
                    if (mode == TextPathMode.Arc) point.y += line.baseline - bounds.center.y;
                    else point += new Vector2(-tangent.y, tangent.x) * (line.baseline - firstBaseline);
                }
                for (int v = start; v < start + 4; v++)
                {
                    ref Vector3 vertex = ref vertices[v];
                    float x = vertex.x - pivot.x, y = vertex.y - pivot.y;
                    vertex.x = point.x + tangent.x * x - tangent.y * y;
                    vertex.y = point.y + tangent.y * x + tangent.x * y;
                }
            }
            return true;
        }

        private static bool IsMark(in TMP_CharacterInfo glyph)
        {
            if (glyph.elementType != TMP_TextElementType.Character) return false;
            uint scalar = glyph.textElement?.unicode ?? glyph.character;
            // Presenters may supply a full scalar while TMP's char holds only one UTF-16 code unit.
            if (scalar > 0x10FFFF || scalar is >= 0xD800 and <= 0xDFFF) return false;
            return CharUnicodeInfo.GetUnicodeCategory((int)scalar) is UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
        }
    }
}