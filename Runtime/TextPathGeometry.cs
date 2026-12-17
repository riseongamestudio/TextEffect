using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

namespace RiseOn.TextEffect
{
    /// <summary>A distance-parameterized path in the label's local XY plane.</summary>
    internal sealed class TextPathGeometry
    {
        private const float Epsilon = 0.000001f;
        private readonly List<Curve> curves = new List<Curve>(8);
        private readonly List<Sample> samples = new List<Sample>(128);
        private bool arc;
        private Vector2 center;
        private double radius;
        private double halfAngle;
        private double height;
        private float direction;
        private float width;

        internal float Length { get; private set; }

        internal bool BuildArc(Rect rect, float curvature)
        {
            Clear();
            if (!Finite(rect.x) || !Finite(rect.y) || !Finite(rect.width) || !Finite(rect.height)
                || !Finite(curvature) || rect.width <= Epsilon) return false;
            arc = true;
            center = rect.center;
            if (!Finite(center))
            {
                Clear();
                return false;
            }
            width = rect.width;
            direction = Mathf.Sign(curvature);
            height = Math.Abs(Mathf.Clamp(curvature, -1f, 1f)) * width * 0.5;
            if (height <= width * 0.000001)
            {
                height = 0;
                Length = width;
                return true;
            }
            double halfWidth = width * 0.5;
            radius = (halfWidth * halfWidth + height * height) / (2.0 * height);
            halfAngle = 2.0 * Math.Atan(height / halfWidth);
            Length = (float)(2.0 * radius * halfAngle);
            if (Finite(Length)) return true;
            Clear();
            return false;
        }

        internal bool BuildSpline(SplineContainer container, Transform textTransform)
        {
            Clear();
            if (!container || !textTransform || container.Spline == null || container.Spline.Count < 2)
                return false;
            var spline = container.Spline;
            var matrix = textTransform.worldToLocalMatrix * container.transform.localToWorldMatrix;
            int count = spline.Closed ? spline.Count : spline.Count - 1;
            for (int index = 0; index < count; index++)
            {
                var source = spline.GetCurve(index);
                var curve = new Curve(
                    matrix.MultiplyPoint3x4((Vector3)source.P0),
                    matrix.MultiplyPoint3x4((Vector3)source.P1),
                    matrix.MultiplyPoint3x4((Vector3)source.P2),
                    matrix.MultiplyPoint3x4((Vector3)source.P3));
                if (!curve.IsFinite)
                {
                    Clear();
                    return false;
                }
                curves.Add(curve);
                if (samples.Count == 0) samples.Add(new Sample(index, 0, 0, curve.P0));
                float polygonLength = Vector2.Distance(curve.P0, curve.P1)
                    + Vector2.Distance(curve.P1, curve.P2) + Vector2.Distance(curve.P2, curve.P3);
                // Both flatness and arc-length error are bounded in final label coordinates.
                float tolerance = Mathf.Max(0.0001f, polygonLength * 0.000005f);
                Subdivide(curve, index, 0, 1, tolerance, 0);
            }
            if (samples.Count > 1 && Length > Epsilon && Finite(Length)) return true;
            Clear();
            return false;
        }

        internal void Evaluate(float distance, out Vector2 position, out Vector2 tangent)
        {
            if (!Finite(distance)) distance = 0;
            if (arc)
            {
                float clamped = Mathf.Clamp(distance, 0, Length);
                if (height == 0)
                {
                    position = new Vector2(center.x - width * 0.5f + distance, center.y);
                    tangent = Vector2.right;
                    return;
                }
                double angle = clamped / radius - halfAngle;
                double sineHalf = Math.Sin(angle * 0.5);
                position = new Vector2(center.x + (float)(radius * Math.Sin(angle)),
                    center.y + direction * (float)(height - 2.0 * radius * sineHalf * sineHalf));
                tangent = new Vector2((float)Math.Cos(angle), -direction * (float)Math.Sin(angle));
                position += tangent * (distance - clamped);
                return;
            }
            if (samples.Count < 2)
            {
                position = Vector2.zero;
                tangent = Vector2.right;
                return;
            }
            float bounded = Mathf.Clamp(distance, 0, Length);
            int low = 1;
            int high = samples.Count - 1;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (samples[middle].Distance < bounded) low = middle + 1;
                else high = middle;
            }
            var before = samples[low - 1];
            var after = samples[low];
            float fraction = Mathf.InverseLerp(before.Distance, after.Distance, bounded);
            float start = before.Curve == after.Curve ? before.T : 0;
            float t = Mathf.LerpUnclamped(start, after.T, fraction);
            var active = curves[after.Curve];
            position = active.Position(t);
            tangent = active.Tangent(t);
            if (tangent.sqrMagnitude <= Epsilon * Epsilon) tangent = after.Position - before.Position;
            // Unity's Normalize discards accepted spans shorter than its own epsilon.
            float magnitude = tangent.magnitude;
            tangent = magnitude > 0 && Finite(magnitude) ? tangent / magnitude : Vector2.right;
            position += tangent * (distance - bounded);
        }

        private void Clear()
        {
            arc = false;
            Length = 0;
            curves.Clear();
            samples.Clear();
        }

        private void Subdivide(Curve curve, int index, float from, float to, float tolerance, int depth)
        {
            float chord = Vector2.Distance(curve.P0, curve.P3);
            float polygon = Vector2.Distance(curve.P0, curve.P1)
                + Vector2.Distance(curve.P1, curve.P2) + Vector2.Distance(curve.P2, curve.P3);
            // A flat cubic can still have a nonuniform parameter speed. Bound the control-polygon
            // deviation from its linear parameterization as well as its geometric curvature.
            float parameterError = Mathf.Max(
                Vector2.Distance(curve.P1, Vector2.LerpUnclamped(curve.P0, curve.P3, 1f / 3f)),
                Vector2.Distance(curve.P2, Vector2.LerpUnclamped(curve.P0, curve.P3, 2f / 3f)));
            if (depth >= 16 || (polygon - chord <= tolerance && parameterError <= tolerance))
            {
                var previous = samples[samples.Count - 1];
                float length = Vector2.Distance(previous.Position, curve.P3);
                if (length > Epsilon)
                {
                    Length += length;
                    samples.Add(new Sample(index, to, Length, curve.P3));
                }
                return;
            }
            var a = (curve.P0 + curve.P1) * 0.5f;
            var b = (curve.P1 + curve.P2) * 0.5f;
            var c = (curve.P2 + curve.P3) * 0.5f;
            var d = (a + b) * 0.5f;
            var e = (b + c) * 0.5f;
            var middle = (d + e) * 0.5f;
            float half = (from + to) * 0.5f;
            Subdivide(new Curve(curve.P0, a, d, middle), index, from, half, tolerance, depth + 1);
            Subdivide(new Curve(middle, e, c, curve.P3), index, half, to, tolerance, depth + 1);
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector2 value) => Finite(value.x) && Finite(value.y);

        private readonly struct Sample
        {
            internal readonly int Curve;
            internal readonly float T;
            internal readonly float Distance;
            internal readonly Vector2 Position;
            internal Sample(int curve, float t, float distance, Vector2 position)
            { Curve = curve; T = t; Distance = distance; Position = position; }
        }

        private readonly struct Curve
        {
            internal readonly Vector2 P0, P1, P2, P3;
            internal bool IsFinite => Finite(P0) && Finite(P1) && Finite(P2) && Finite(P3);
            internal Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
            { P0 = a; P1 = b; P2 = c; P3 = d; }
            internal Vector2 Position(float t)
            {
                float u = 1 - t;
                return u * u * u * P0 + 3 * u * u * t * P1 + 3 * u * t * t * P2 + t * t * t * P3;
            }
            internal Vector2 Tangent(float t)
            {
                float u = 1 - t;
                return 3 * (u * u * (P1 - P0) + 2 * u * t * (P2 - P1) + t * t * (P3 - P2));
            }
        }
    }
}