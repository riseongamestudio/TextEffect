using System;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RiseOn.TextEffect.Tests
{
    public sealed class TextEffectPlayerTests
    {
        private GameObject owner;
        private GameObject canvas;
        private TextMeshProUGUI label;
        private TextEffectPlayer player;

        [SetUp]
        public void SetUp()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            Assert.That(font, Is.Not.Null, "Import TMP Essential Resources in the integration host.");
            canvas = new GameObject("TextEffect Canvas", typeof(RectTransform), typeof(Canvas));
            owner = new GameObject("TextEffect real TMP test", typeof(RectTransform), typeof(CanvasRenderer));
            owner.transform.SetParent(canvas.transform, false);
            label = owner.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = 32;
            label.rectTransform.sizeDelta = new Vector2(600, 200);
            label.richText = true;
        }

        [TearDown]
        public void TearDown()
        {
            player?.Dispose();
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            if (canvas != null) UnityEngine.Object.DestroyImmediate(canvas);
        }

        [Test]
        public void EmptyEffectSpanInsideShapedClusterDoesNotAnimate()
        {
            var parsed = EffectMarkup.Parse("A<tilt></tilt>B");
            label.text = parsed.Text;
            // Model a presenter's logical cluster map without requiring native shaping.
            label.OnPreRenderText += info =>
            {
                var first = info.characterInfo[0];
                first.index = 0;
                first.stringLength = 2;
                info.characterInfo[0] = first;
            };
            label.ForceMeshUpdate(true);
            var baseline = Snapshot();
            player = new TextEffectPlayer(label, parsed);
            player.Apply(.2f);
            AssertVerticesEqual(baseline);
        }

        [Test]
        public void DisposalFromPresenterRebuildKeepsFreshLayout()
        {
            var parsed = EffectMarkup.Parse("<tilt>ABC</tilt>");
            label.text = parsed.Text;
            var cancel = false;
            Vector3[][] expected = null;
            label.OnPreRenderText += _ =>
            {
                if (!cancel) return;
                cancel = false;
                expected = Snapshot();
                player.Dispose();
            };
            player = new TextEffectPlayer(label, parsed);
            label.fontSize = 48;
            cancel = true;
            player.Apply(.4f);
            Assert.That(expected, Is.Not.Null);
            AssertVerticesEqual(expected);
        }

        [Test]
        public void NestedEffectsRespectTmpMarkupAndLeaveUntaggedGlyphsUnchanged()
        {
            var parsed = EffectMarkup.Parse("U<b><wave>A<shake><tilt>B</tilt></shake>C</wave></b>Z");
            label.text = parsed.Text;
            label.ForceMeshUpdate(true);
            var baseline = Snapshot();
            player = new TextEffectPlayer(label, parsed);
            player.Apply(0.173f);
            AssertGlyphEqual(baseline, 0);
            AssertGlyphEqual(baseline, 4);
            for (int i = 1; i <= 3; i++) AssertGlyphChanged(baseline, i);
            Assert.That(label.text, Is.EqualTo("U<b>ABC</b>Z"));
            Assert.That(label.textInfo.characterCount, Is.EqualTo(5));
        }

        [Test]
        public void RepeatedProgressHasNoVertexDrift()
        {
            Begin("<wave><shake><tilt>ABC</tilt></shake></wave>");
            player.Apply(0.271f);
            var expected = Snapshot();
            for (int i = 0; i < 500; i++) player.Apply(0.271f);
            AssertVerticesEqual(expected);
            player.Apply(0.91f);
            player.Apply(0.271f);
            AssertVerticesEqual(expected);
        }

        [Test]
        public void RebuildUsesFreshFontSizeAndWrappingLayout()
        {
            var parsed = EffectMarkup.Parse("<wave>ABCD ABCD ABCD</wave>");
            label.text = parsed.Text;
            label.ForceMeshUpdate(true);
            player = new TextEffectPlayer(label, parsed);
            player.Apply(0.123f);
            label.fontSize = 50;
            label.rectTransform.sizeDelta = new Vector2(150, 300);
            label.ForceMeshUpdate(true);
            var animated = Snapshot();
            player.Apply(0.123f);
            AssertVerticesEqual(animated);
            player.Dispose();
            var restored = Snapshot();
            label.ForceMeshUpdate(true);
            AssertVerticesEqual(restored);
            Assert.That(label.textInfo.lineCount, Is.GreaterThan(1));
        }

        [Test]
        public void DisposeRestoresBaselineAndDetachesCallback()
        {
            var parsed = EffectMarkup.Parse("<shake><tilt>ABC</tilt></shake>");
            label.text = parsed.Text;
            label.ForceMeshUpdate(true);
            var baseline = Snapshot();
            player = new TextEffectPlayer(label, parsed);
            player.Apply(0.31f);
            AssertGlyphChanged(baseline, 0);
            player.Dispose();
            player.Dispose();
            AssertVerticesEqual(baseline);
            label.ForceMeshUpdate(true);
            player.Apply(0.7f);
            AssertVerticesEqual(baseline);
        }

        [Test]
        public void ReplacedPooledMessageIsNotAnimatedByOldOwner()
        {
            Begin("<shake>OLD</shake>");
            player.Apply(0.4f);
            owner.SetActive(false);
            label.text = "NEW MESSAGE";
            owner.SetActive(true);
            label.ForceMeshUpdate(true);
            var expected = Snapshot();
            player.Apply(0.8f);
            AssertVerticesEqual(expected);
            player.Dispose();
            AssertVerticesEqual(expected);
            player = new TextEffectPlayer(label, EffectMarkup.Parse("NEW MESSAGE"));
            player.Apply(0.4f);
            AssertVerticesEqual(expected);
        }

        [Test]
        public void DisposeWithPendingNewTextBuildsNewGeometry()
        {
            Begin("<tilt>OLD</tilt>");
            player.Apply(0.2f);
            label.text = "REPLACEMENT";
            player.Dispose();
            var expected = Snapshot();
            Assert.That(label.textInfo.characterCount, Is.EqualTo(11));
            label.ForceMeshUpdate(true);
            AssertVerticesEqual(expected);
        }

        [Test]
        public void NewPlayerCanOwnReusedLabelAfterOldPlayerDisposes()
        {
            Begin("<wave>FIRST</wave>");
            player.Apply(0.4f);
            player.Dispose();
            var parsed = EffectMarkup.Parse("X<tilt>NEW</tilt>Z");
            label.text = parsed.Text;
            label.ForceMeshUpdate(true);
            var baseline = Snapshot();
            player = new TextEffectPlayer(label, parsed);
            player.Apply(0.4f);
            AssertGlyphEqual(baseline, 0);
            AssertGlyphChanged(baseline, 1);
            AssertGlyphEqual(baseline, 4);
        }

        [Test]
        public void InvalidProgressIsRejectedWithoutCorruptingMesh()
        {
            Begin("<wave>ABC</wave>");
            player.Apply(0.25f);
            var baseline = Snapshot();
            Assert.Throws<ArgumentOutOfRangeException>(() => player.Apply(float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => player.Apply(float.PositiveInfinity));
            AssertVerticesEqual(baseline);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PathAndAnimatedGlyphsComposeInEitherRegistrationOrder(bool pathFirst)
        {
            label.alignment = TextAlignmentOptions.Center;
            TextOnPath path = pathFirst ? owner.AddComponent<TextOnPath>() : null;
            Begin("<wave><tilt>AVATAR</tilt></wave>");
            if (!pathFirst) path = owner.AddComponent<TextOnPath>();
            player.Apply(.3f);
            var straight = Snapshot();
            path.Curvature = .25f;
            AssertGlyphChanged(straight, 2);
            var curved = Snapshot();
            for (int i = 0; i < 32; i++) player.Apply(.3f);
            AssertVerticesEqual(curved);
            label.ForceMeshUpdate();
            AssertVerticesEqual(curved);
            path.Curvature = 0;
            AssertVerticesEqual(straight);
        }

        [Test]
        public void PathUsesLogicalClusterMapEvenWhenPresenterSubscribesLater()
        {
            label.text = "AB";
            var path = owner.AddComponent<TextOnPath>();
            label.alignment = TextAlignmentOptions.Left;
            label.OnPreRenderText += info =>
            {
                info.characterInfo[1].index = info.characterInfo[0].index;
                info.characterInfo[1].stringLength = info.characterInfo[0].stringLength = 2;
            };
            label.ForceMeshUpdate();
            var baseline = Snapshot()[0];
            path.Curvature = .9f;
            Assert.That(label.textInfo.characterInfo[1].index, Is.Zero);
            var result = label.textInfo.meshInfo[0].vertices;
            for (int i = 0; i < 4; ++i)
                for (int j = 4; j < 8; ++j)
                    Assert.That(Vector3.Distance(result[i], result[j]),
                        Is.EqualTo(Vector3.Distance(baseline[i], baseline[j])).Within(.001f));
            path.enabled = false;
            label.ForceMeshUpdate();
            AssertVerticesEqual(new[] { baseline });
        }

        [Test]
        public void SupplementaryCombiningMarkKeepsTheSameClusterTransformAsBmpMark()
        {
            label.rectTransform.sizeDelta = new Vector2(200, 40);
            var path = owner.AddComponent<TextOnPath>();
            path.Curvature = .7f;
            var bmp = MarkInfo(0x0301);
            Assert.That(path.ApplyToFreshVertices(bmp), Is.True);
            foreach (char codeUnit in new[] { unchecked((char)0x1D165), '\uD834' })
            {
                var supplementary = MarkInfo(0x1D165);
                supplementary.characterInfo[1].character = codeUnit;
                Assert.That(path.ApplyToFreshVertices(supplementary), Is.True);
                for (int i = 0; i < 8; i++)
                    Assert.That(Vector3.Distance(bmp.meshInfo[0].vertices[i], supplementary.meshInfo[0].vertices[i]),
                        Is.LessThan(.001f), $"vertex {i}");
            }
            var ordinary = MarkInfo('B');
            Assert.That(path.ApplyToFreshVertices(ordinary), Is.True);
            foreach (uint scalar in new uint[] { 0x110000, uint.MaxValue, 0xD834, 0xDD65 })
            {
                var malformed = MarkInfo(scalar);
                Assert.That(path.ApplyToFreshVertices(malformed), Is.True);
                for (int i = 0; i < 8; i++)
                    Assert.That(Vector3.Distance(ordinary.meshInfo[0].vertices[i], malformed.meshInfo[0].vertices[i]),
                        Is.LessThan(.001f), $"invalid scalar {scalar}, vertex {i}");
            }
            var missingElement = MarkInfo(0xD834);
            missingElement.characterInfo[1].textElement = null;
            Assert.That(path.ApplyToFreshVertices(missingElement), Is.True);
        }

        private static TMP_TextInfo MarkInfo(uint scalar)
        {
            var vertices = new[]
            {
                new Vector3(-60, 0), new Vector3(-60, 20), new Vector3(-40, 20), new Vector3(-40, 0),
                new Vector3(-48, 18), new Vector3(-48, 28), new Vector3(-40, 28), new Vector3(-40, 18)
            };
            var info = new TMP_TextInfo
            {
                characterCount = 2, lineCount = 1, materialCount = 1,
                lineInfo = new[] { new TMP_LineInfo { alignment = HorizontalAlignmentOptions.Left } },
                meshInfo = new[] { new TMP_MeshInfo { vertices = vertices } },
                characterInfo = new TMP_CharacterInfo[2]
            };
            for (int i = 0; i < 2; i++)
                info.characterInfo[i] = new TMP_CharacterInfo
                {
                    isVisible = true, index = i, stringLength = i == 0 ? 1 : scalar > 0xFFFF ? 2 : 1,
                    character = i == 0 ? 'A' : unchecked((char)scalar), vertexIndex = i * 4,
                    textElement = new TMP_Character(i == 0 ? 65u : scalar, new UnityEngine.TextCore.Glyph()),
                    elementType = TMP_TextElementType.Character,
                    bottomLeft = vertices[i * 4], topRight = vertices[i * 4 + 2]
                };
            return info;
        }

        private void Begin(string markup)
        {
            var parsed = EffectMarkup.Parse(markup);
            label.text = parsed.Text;
            player = new TextEffectPlayer(label, parsed);
        }

        private Vector3[][] Snapshot()
        {
            var result = new Vector3[label.textInfo.materialCount][];
            for (int i = 0; i < result.Length; i++) result[i] = (Vector3[])label.textInfo.meshInfo[i].vertices.Clone();
            return result;
        }

        private void AssertVerticesEqual(Vector3[][] expected)
        {
            Assert.That(label.textInfo.materialCount, Is.EqualTo(expected.Length));
            for (int m = 0; m < expected.Length; m++)
            {
                var actual = label.textInfo.meshInfo[m].vertices;
                Assert.That(actual.Length, Is.EqualTo(expected[m].Length));
                for (int v = 0; v < actual.Length; v++)
                    Assert.That(Vector3.Distance(actual[v], expected[m][v]), Is.LessThan(0.0001f), $"material {m}, vertex {v}");
            }
        }

        private void AssertGlyphEqual(Vector3[][] expected, int index)
        {
            var glyph = label.textInfo.characterInfo[index];
            Assert.That(glyph.isVisible, Is.True);
            for (int v = glyph.vertexIndex; v < glyph.vertexIndex + 4; v++)
                Assert.That(Vector3.Distance(expected[glyph.materialReferenceIndex][v], label.textInfo.meshInfo[glyph.materialReferenceIndex].vertices[v]), Is.LessThan(0.0001f), $"glyph {index}, vertex {v}");
        }

        private void AssertGlyphChanged(Vector3[][] expected, int index)
        {
            var glyph = label.textInfo.characterInfo[index];
            float distance = 0;
            for (int v = glyph.vertexIndex; v < glyph.vertexIndex + 4; v++)
                distance += Vector3.Distance(expected[glyph.materialReferenceIndex][v], label.textInfo.meshInfo[glyph.materialReferenceIndex].vertices[v]);
            Assert.That(distance, Is.GreaterThan(0.001f), $"glyph {index} must be animated");
        }
    }
}