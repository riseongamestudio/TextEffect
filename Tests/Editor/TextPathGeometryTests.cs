using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

namespace RiseOn.TextEffect.Tests
{
    public sealed class TextPathGeometryTests
    {
        private GameObject pathObject;
        private GameObject labelObject;

        [TearDown]
        public void TearDown()
        {
            if (pathObject) Object.DestroyImmediate(pathObject);
            if (labelObject) Object.DestroyImmediate(labelObject);
        }

        [Test]
        public void StraightArcUsesRectCenterWidthAndLinearExtrapolation()
        {
            var path = new TextPathGeometry();
            Assert.That(path.BuildArc(new Rect(10, 20, 200, 40), 0), Is.True);
            Assert.That(path.Length, Is.EqualTo(200));
            Point(path, 0, new Vector2(10, 40), Vector2.right);
            Point(path, 100, new Vector2(110, 40), Vector2.right);
            Point(path, -10, new Vector2(0, 40), Vector2.right);
            Point(path, 210, new Vector2(220, 40), Vector2.right);
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void MaximumArcIsSignedSemicircleWithExactArcLength(float sign)
        {
            var path = new TextPathGeometry();
            Assert.That(path.BuildArc(new Rect(-100, -20, 200, 40), sign), Is.True);
            Assert.That(path.Length, Is.EqualTo(100 * Mathf.PI).Within(0.0001f));
            Point(path, 0, new Vector2(-100, 0), new Vector2(0, sign));
            Point(path, path.Length * 0.5f, new Vector2(0, sign * 100), Vector2.right);
            Point(path, path.Length, new Vector2(100, 0), new Vector2(0, -sign));
            Point(path, -10, new Vector2(-100, -sign * 10), new Vector2(0, sign));
            Point(path, path.Length + 10, new Vector2(100, -sign * 10), new Vector2(0, -sign));
        }

        [Test]
        public void PartialArcUsesSignedSagittaAndChangesWhenRectWidthChanges()
        {
            var path = new TextPathGeometry();
            path.BuildArc(new Rect(-100, 0, 200, 0), 0.25f);
            Point(path, path.Length * 0.5f, new Vector2(0, 25), Vector2.right);
            path.BuildArc(new Rect(-200, 0, 400, 0), -0.25f);
            Point(path, path.Length * 0.5f, new Vector2(0, -50), Vector2.right);
            Point(path, 0, new Vector2(-200, 0), new Vector2(15f / 17f, -8f / 17f));
        }

        [Test]
        public void CurvatureClampsAndNearZeroRemainsStable()
        {
            var path = new TextPathGeometry();
            path.BuildArc(new Rect(-100, 0, 200, 0), 8);
            Point(path, path.Length * 0.5f, new Vector2(0, 100), Vector2.right);
            path.BuildArc(new Rect(-100, 0, 200, 0), 0.00000001f);
            Point(path, 100, Vector2.zero, Vector2.right);
        }

        [Test]
        public void InvalidRebuildDiscardsPreviousGeometry()
        {
            var path = new TextPathGeometry();
            path.BuildArc(new Rect(0, 0, 200, 40), 1);
            Assert.That(path.BuildArc(new Rect(0, 0, 0, 40), 1), Is.False);
            Assert.That(path.Length, Is.Zero);
            Point(path, 100, Vector2.zero, Vector2.right);
            Assert.That(path.BuildArc(new Rect(0, 0, 200, 40), float.NaN), Is.False);
            Assert.That(path.BuildSpline(null, null), Is.False);
        }

        [Test]
        public void StraightSplineMapsDistanceRatherThanBezierParameter()
        {
            var container = CreatePath();
            // Zero knot handles make the cubic speed vary, despite its straight geometry.
            container.Spline = new Spline(new[] { Knot(0, 0), Knot(120, 0) });
            var path = new TextPathGeometry();
            Assert.That(path.BuildSpline(container, labelObject.transform), Is.True);
            Assert.That(path.Length, Is.EqualTo(120).Within(0.001f));
            Point(path, 12, new Vector2(12, 0), Vector2.right, 0.002f);
            Point(path, 90, new Vector2(90, 0), Vector2.right, 0.002f);
            Point(path, -20, new Vector2(-20, 0), Vector2.right);
            Point(path, 140, new Vector2(140, 0), Vector2.right);
        }

        [Test]
        public void SplineLengthAndTangentIncludeRelativeTranslationRotationAndScale()
        {
            var container = CreatePath();
            container.Spline = new Spline(new[] { Knot(0, 0), Knot(100, 0) });
            container.transform.SetPositionAndRotation(new Vector3(23, -10, 4), Quaternion.Euler(0, 0, 37));
            container.transform.localScale = new Vector3(3, 2, 1);
            labelObject.transform.SetPositionAndRotation(new Vector3(-5, 8, 4), Quaternion.Euler(0, 0, -20));
            labelObject.transform.localScale = new Vector3(2, 5, 1);
            var local = labelObject.transform.worldToLocalMatrix * container.transform.localToWorldMatrix;
            Vector2 a = local.MultiplyPoint3x4(Vector3.zero);
            Vector2 b = local.MultiplyPoint3x4(new Vector3(100, 0, 0));
            var path = new TextPathGeometry();
            Assert.That(path.BuildSpline(container, labelObject.transform), Is.True);
            Assert.That(path.Length, Is.EqualTo(Vector2.Distance(a, b)).Within(0.003f));
            Point(path, path.Length * 0.3f, Vector2.Lerp(a, b, 0.3f), (b - a).normalized, 0.004f);
        }

        [Test]
        public void CurvedSplineAgreesWithIndependentDenseArcLengthReference()
        {
            var container = CreatePath();
            container.Spline = new Spline(new[]
            {
                new BezierKnot(new float3(0, 0, 0), float3.zero, new float3(0, 200, 0)),
                new BezierKnot(new float3(200, 0, 0), new float3(0, 200, 0), float3.zero)
            });
            var path = new TextPathGeometry();
            Assert.That(path.BuildSpline(container, labelObject.transform), Is.True);
            double reference = 0;
            Vector2 previous = Vector2.zero;
            for (int i = 1; i <= 20000; i++)
            {
                float t = i / 20000f;
                // Independent explicit cubic with P0=(0,0), P1=(0,200), P2=(200,200), P3=(200,0).
                var next = new Vector2(200 * t * t * (3 - 2 * t), 600 * t * (1 - t));
                reference += Vector2.Distance(previous, next);
                previous = next;
            }
            Assert.That(path.Length, Is.EqualTo(reference).Within(0.015));
            Point(path, path.Length * 0.5f, new Vector2(100, 150), Vector2.right, 0.01f);
            path.Evaluate(path.Length * 0.25f, out var quarter, out var tangent);
            Assert.That(quarter.x, Is.LessThan(100));
            Assert.That(quarter.y, Is.GreaterThan(0));
            Assert.That(tangent.x, Is.GreaterThan(0));
            Assert.That(tangent.y, Is.GreaterThan(0));
            Assert.That(tangent.magnitude, Is.EqualTo(1).Within(0.0001f));
        }

        [Test]
        public void DegenerateKnotsAreSkippedAndFirstSplineIsUsed()
        {
            var container = CreatePath();
            container.Splines = new[]
            {
                new Spline(new[] { Knot(0, 0), Knot(0, 0), Knot(100, 0), Knot(100, 0) }),
                new Spline(new[] { Knot(0, 0), Knot(0, 900) })
            };
            var path = new TextPathGeometry();
            Assert.That(path.BuildSpline(container, labelObject.transform), Is.True);
            Assert.That(path.Length, Is.EqualTo(100).Within(0.001f));
            Point(path, 50, new Vector2(50, 0), Vector2.right);
            container.Spline = new Spline(new[] { Knot(10, 10), Knot(10, 10) });
            Assert.That(path.BuildSpline(container, labelObject.transform), Is.False);
            Assert.That(path.Length, Is.Zero);
        }

        [Test]
        public void ClosedSplineIncludesClosingSegmentAndProjectsIntoLabelPlane()
        {
            var container = CreatePath();
            container.Spline = new Spline(new[] { Knot(0, 0), Knot(30, 0), Knot(30, 40) }, true);
            var path = new TextPathGeometry();
            Assert.That(path.BuildSpline(container, labelObject.transform), Is.True);
            Assert.That(path.Length, Is.EqualTo(120).Within(0.003f));
            Point(path, 95, new Vector2(15, 20), new Vector2(-0.6f, -0.8f), 0.005f);
            // A path whose motion is entirely out of the label plane has no usable length.
            container.Spline = new Spline(new[]
            {
                new BezierKnot(float3.zero), new BezierKnot(new float3(0, 0, 40))
            });
            Assert.That(path.BuildSpline(container, labelObject.transform), Is.False);
        }

        [Test]
        public void AcceptedShortSplineKeepsUnitTangentAndEndpointExtrapolation()
        {
            var container = CreatePath();
            var path = new TextPathGeometry();
            foreach (float length in new[] { .000005f, .0000011f })
            {
                container.Spline = new Spline(new[] { Knot(0, 0), Knot(length, 0) });
                Assert.That(path.BuildSpline(container, labelObject.transform), Is.True);
                Assert.That(path.Length, Is.EqualTo(length).Within(1e-9f));
                Point(path, 0, Vector2.zero, Vector2.right, 1e-8f);
                Point(path, path.Length, new Vector2(length, 0), Vector2.right, 1e-8f);
                Point(path, -10, new Vector2(-10, 0), Vector2.right);
                Point(path, path.Length + 10, new Vector2(length + 10, 0), Vector2.right);
            }
            container.Spline = new Spline(new[] { Knot(0, 0), Knot(0, 0) });
            Assert.That(path.BuildSpline(container, labelObject.transform), Is.False);
            Point(path, 0, Vector2.zero, Vector2.right);
        }

        private SplineContainer CreatePath()
        {
            pathObject = new GameObject("Text path test");
            labelObject = new GameObject("Text label test");
            return pathObject.AddComponent<SplineContainer>();
        }

        private static BezierKnot Knot(float x, float y) => new BezierKnot(new float3(x, y, 0));

        private static void Point(TextPathGeometry path, float distance, Vector2 expected, Vector2 direction,
            float tolerance = 0.001f)
        {
            path.Evaluate(distance, out var position, out var tangent);
            Assert.That(position.x, Is.EqualTo(expected.x).Within(tolerance), "position.x");
            Assert.That(position.y, Is.EqualTo(expected.y).Within(tolerance), "position.y");
            Assert.That(tangent.x, Is.EqualTo(direction.x).Within(tolerance), "tangent.x");
            Assert.That(tangent.y, Is.EqualTo(direction.y).Within(tolerance), "tangent.y");
            Assert.That(tangent.magnitude, Is.EqualTo(1).Within(0.0001f), "unit tangent");
        }
    }
}