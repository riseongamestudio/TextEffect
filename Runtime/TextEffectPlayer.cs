using System;
using TMPro;
using UnityEngine;

namespace RiseOn.TextEffect
{
    /// <summary>Applies deterministic glyph effects to a TMP label owned by one active message.</summary>
    public sealed class TextEffectPlayer : IDisposable
    {
        private struct MaterialVertices
        {
            public Vector3[] Original;
            public Vector3[] Current;
            public int Count;
        }

        private struct Glyph
        {
            public int Material;
            public int Vertex;
            public int SourceIndex;
            public int Wave;
            public int Shake;
            public int Tilt;
            public float Height;
        }

        private readonly TMP_Text target;
        private readonly string source;
        private readonly EffectSpan[] spans;
        private MaterialVertices[] materials = Array.Empty<MaterialVertices>();
        private Glyph[] glyphs = Array.Empty<Glyph>();
        private int materialCount;
        private int glyphCount;
        private int generation;
        private float progress;
        private bool disposed;

        /// <summary>The caller must assign parsed.Text to target.text before constructing the player.</summary>
        public TextEffectPlayer(TMP_Text target, ParsedText parsed)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));
            if (parsed == null)
                throw new ArgumentNullException(nameof(parsed));
            this.target = target;
            source = parsed.Text;
            spans = parsed.Spans == null ? Array.Empty<EffectSpan>() : (EffectSpan[])parsed.Spans.Clone();
            target.OnPreRenderText += OnPreRenderText;
            try
            {
                target.ForceMeshUpdate(true);
            }
            catch
            {
                target.OnPreRenderText -= OnPreRenderText;
                throw;
            }
        }

        /// <summary>Updates normalized lifetime progress. Steady-state updates allocate no managed memory.</summary>
        public void Apply(float progress)
        {
            if (disposed || target == null)
                return;
            if (float.IsNaN(progress) || float.IsInfinity(progress))
                throw new ArgumentOutOfRangeException(nameof(progress));
            this.progress = Mathf.Clamp01(progress);

            // Rebuild from TMP layout, never from previously animated vertices. This also
            // handles inactive pooled labels, changed text, fonts, wrapping and materials.
            if (target.havePropertiesChanged || !HasCurrentGeometry(target.textInfo))
            {
                int before = generation;
                target.ForceMeshUpdate(true);
                if (disposed || target == null)
                    return;
                if (generation != before)
                    return; // TMP has already uploaded the callback's modified geometry.
            }

            if (!HasCurrentGeometry(target.textInfo))
                return;
            RestoreVertices();
            Animate();
            if (target.TryGetComponent<TextOnPath>(out var path)) path.ApplyToFreshVertices(target.textInfo);
            target.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
        }

        private void OnPreRenderText(TMP_TextInfo info)
        {
            if (disposed)
                return;
            Capture(info);
            Animate(); // TMP uploads this mesh after invoking OnPreRenderText.
        }

        private void Capture(TMP_TextInfo info)
        {
            generation++;
            materialCount = info.materialCount;
            if (materials.Length < materialCount)
                Array.Resize(ref materials, materialCount);
            for (int i = 0; i < materialCount; i++)
            {
                ref MaterialVertices material = ref materials[i];
                material.Current = info.meshInfo[i].vertices;
                material.Count = material.Current == null ? 0 : material.Current.Length;
                if (material.Original == null || material.Original.Length < material.Count)
                    material.Original = new Vector3[material.Count];
                if (material.Count != 0)
                    Array.Copy(material.Current, material.Original, material.Count);
            }

            glyphCount = 0;
            // Returning the label to a pool or replacing its message invalidates these
            // spans. Keep the new baseline for disposal without touching the new text.
            if (!string.Equals(target.text, source, StringComparison.Ordinal))
                return;
            if (glyphs.Length < info.characterCount)
                Array.Resize(ref glyphs, info.characterCount);
            for (int i = 0; i < info.characterCount; i++)
            {
                TMP_CharacterInfo character = info.characterInfo[i];
                if (!character.isVisible)
                    continue;
                var glyph = new Glyph
                {
                    Material = character.materialReferenceIndex,
                    Vertex = character.vertexIndex,
                    SourceIndex = character.index
                };
                for (int s = 0; s < spans.Length; s++)
                {
                    EffectSpan span = spans[s];
                    // A shaped glyph may cover several UTF-16 units (for example an Arabic ligature).
                    if (span.End <= span.Start || character.index + Math.Max(1, character.stringLength) <= span.Start || character.index >= span.End)
                        continue;
                    switch (span.Name)
                    {
                        case "wave": glyph.Wave++; break;
                        case "shake": glyph.Shake++; break;
                        case "tilt": glyph.Tilt++; break;
                    }
                }
                if ((glyph.Wave | glyph.Shake | glyph.Tilt) == 0 || glyph.Material < 0 ||
                    glyph.Material >= materialCount || glyph.Vertex < 0 ||
                    glyph.Vertex + 3 >= materials[glyph.Material].Count)
                    continue;
                Vector3[] original = materials[glyph.Material].Original;
                glyph.Height = Vector3.Distance(original[glyph.Vertex], original[glyph.Vertex + 1]);
                glyphs[glyphCount++] = glyph;
            }
        }

        private bool HasCurrentGeometry(TMP_TextInfo info)
        {
            if (generation == 0 || info == null || info.materialCount != materialCount)
                return false;
            for (int i = 0; i < materialCount; i++)
            {
                Vector3[] vertices = info.meshInfo[i].vertices;
                if (!ReferenceEquals(vertices, materials[i].Current) ||
                    (vertices == null ? 0 : vertices.Length) != materials[i].Count)
                    return false;
            }
            return true;
        }

        private void RestoreVertices()
        {
            for (int i = 0; i < materialCount; i++)
                if (materials[i].Count != 0)
                    Array.Copy(materials[i].Original, materials[i].Current, materials[i].Count);
        }

        private void Animate()
        {
            float phase = progress * Mathf.PI * 4f;
            for (int i = 0; i < glyphCount; i++)
            {
                Glyph glyph = glyphs[i];
                Vector3[] original = materials[glyph.Material].Original;
                Vector3[] vertices = materials[glyph.Material].Current;
                int start = glyph.Vertex;
                Vector3 center = (original[start] + original[start + 2]) * 0.5f;
                float offsetX = Mathf.Sin(phase * 7f + glyph.SourceIndex * 2.399963f) *
                    glyph.Height * 0.045f * glyph.Shake;
                float offsetY = Mathf.Sin(phase + glyph.SourceIndex * 0.7f) *
                    glyph.Height * 0.12f * glyph.Wave +
                    Mathf.Cos(phase * 9f + glyph.SourceIndex * 1.618034f) *
                    glyph.Height * 0.045f * glyph.Shake;
                float angle = glyph.Tilt * 10f * Mathf.Deg2Rad;
                float sine = Mathf.Sin(angle);
                float cosine = Mathf.Cos(angle);
                for (int v = start; v < start + 4; v++)
                {
                    Vector3 point = original[v] - center;
                    vertices[v] = new Vector3(
                        point.x * cosine - point.y * sine + center.x + offsetX,
                        point.x * sine + point.y * cosine + center.y + offsetY,
                        original[v].z);
                }
            }
        }

        /// <summary>Restores the latest unanimated layout and detaches from TMP. Safe to call repeatedly.</summary>
        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            target.OnPreRenderText -= OnPreRenderText;
            if (target == null)
                return;
            // TMP may already have replaced the contents of reused arrays before our
            // pre-render callback runs. Regenerate after detaching instead of restoring
            // a possibly older layout into those arrays. Reentrant Dispose is a no-op.
            target.ForceMeshUpdate(true);
        }
    }
}