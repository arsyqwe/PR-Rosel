using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Shapes of the display, drawn as meshes with soft rims, so that they are sharp at every size without pictures.
    /// Angles in degrees, clockwise from the top.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public abstract class Drawn : MaskableGraphic
    {
        /// <summary>Width of a soft rim: one pixel, in the units of this shape.</summary>
        protected float Soft => canvas == null ? 1f : 1f / Mathf.Max(0.01f, canvas.scaleFactor * Mathf.Abs(rectTransform.localScale.x));

        protected static Color32 Clear(Color32 c) => new Color32(c.r, c.g, c.b, 0);
        static readonly Vector4 None = Vector4.zero;
        static void Point(VertexHelper h, Vector2 p, Color32 c) => h.AddVert(p, c, None);
        public static Vector2 Way(float degrees) => new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad));

        /// <summary>Part of a ring; its colour may change from its start to its end.</summary>
        protected void Arc(VertexHelper h, Vector2 middle, float inner, float outer, float from, float to, Color32 start, Color32 end)
        {
            if (to - from < 0.01f) return;
            int steps = Mathf.Max(1, Mathf.CeilToInt((to - from) / 3f)), v = h.currentVertCount;
            float soft = Soft;
            for (int k = 0; k <= steps; k++)
            {
                Vector2 way = Way(Mathf.Lerp(from, to, (float)k / steps));
                Color32 c = Color32.Lerp(start, end, (float)k / steps);
                Point(h, middle + way * Mathf.Max(0f, inner - soft), Clear(c));
                Point(h, middle + way * inner, c);
                Point(h, middle + way * outer, c);
                Point(h, middle + way * (outer + soft), Clear(c));
                if (k == 0) continue;
                int b = v + 4 * k, a = b - 4;
                for (int q = 0; q < 3; q++) { h.AddTriangle(a + q, a + q + 1, b + q + 1); h.AddTriangle(a + q, b + q + 1, b + q); }
            }
        }

        protected void Disc(VertexHelper h, Vector2 middle, float radius, Color32 c) => Arc(h, middle, 0f, radius, 0f, 360f, c, c);

        protected static void Line(VertexHelper h, Vector2 a, Vector2 b, float half, float soft, Color32 c)
        {
            Vector2 side = new Vector2(b.y - a.y, a.x - b.x).normalized;
            int v = h.currentVertCount;
            foreach (Vector2 p in new[] { a, b })
            {
                Point(h, p - side * (half + soft), Clear(c));
                Point(h, p - side * half, c);
                Point(h, p + side * half, c);
                Point(h, p + side * (half + soft), Clear(c));
            }
            for (int q = 0; q < 3; q++) { h.AddTriangle(v + q, v + q + 1, v + q + 5); h.AddTriangle(v + q, v + q + 5, v + q + 4); }
        }

        protected static void Triangle(VertexHelper h, Vector2 a, Vector2 b, Vector2 c, Color32 colour)
        {
            int v = h.currentVertCount;
            Point(h, a, colour);
            Point(h, b, colour);
            Point(h, c, colour);
            h.AddTriangle(v, v + 1, v + 2);
        }

        /// <summary>Plate with round corners.</summary>
        protected void Box(VertexHelper h, Rect r, float round, Color32 c)
        {
            round = Mathf.Min(round, Mathf.Min(r.width, r.height) / 2f);
            int v = h.currentVertCount, n = 0;
            float soft = Soft;
            Point(h, r.center, c);
            for (int corner = 0; corner < 4; corner++)
            {
                var middle = new Vector2(corner < 2 ? r.xMax - round : r.xMin + round, corner == 0 || corner == 3 ? r.yMax - round : r.yMin + round);
                for (int k = 0; k <= 6; k++, n++)
                {
                    Vector2 way = Way(corner * 90f + k * 15f);
                    Point(h, middle + way * round, c);
                    Point(h, middle + way * (round + soft), Clear(c));
                }
            }
            for (int k = 0; k < n; k++)
            {
                int a = v + 1 + 2 * k, b = v + 1 + 2 * ((k + 1) % n);
                h.AddTriangle(v, a, b);
                h.AddTriangle(a, a + 1, b + 1);
                h.AddTriangle(a, b + 1, b);
            }
        }
    }

    /// <summary>A plain plate; round enough, a disc.</summary>
    public sealed class Plate : Drawn
    {
        public float Round = 10f;
        protected override void OnPopulateMesh(VertexHelper h)
        {
            h.Clear();
            Box(h, rectTransform.rect, Round, color);
        }
    }

    /// <summary>Anything that is drawn by a function given from outside.</summary>
    public sealed class Sketch : Drawn
    {
        public Action<Sketch, VertexHelper> Draw;
        public float Rim => Soft;
        protected override void OnPopulateMesh(VertexHelper h)
        {
            h.Clear();
            Draw?.Invoke(this, h);
        }
        public new void Arc(VertexHelper h, Vector2 middle, float inner, float outer, float from, float to, Color32 start, Color32 end) => base.Arc(h, middle, inner, outer, from, to, start, end);
        public new void Disc(VertexHelper h, Vector2 middle, float radius, Color32 c) => base.Disc(h, middle, radius, c);
        public new void Box(VertexHelper h, Rect r, float round, Color32 c) => base.Box(h, r, round, c);
        public static new void Line(VertexHelper h, Vector2 a, Vector2 b, float half, float soft, Color32 c) => Drawn.Line(h, a, b, half, soft, c);
        public static new void Triangle(VertexHelper h, Vector2 a, Vector2 b, Vector2 c, Color32 colour) => Drawn.Triangle(h, a, b, c, colour);
    }

    /// <summary>Engine speed as a round scale, with the boost of the turbochargers as a thin ring around it.</summary>
    public sealed class Gauge : Drawn
    {
        public const float From = -125f, To = 125f, Radius = 138f;
        public float Rpm, Boost, Redline = 7000f, Shift = 6250f;
        static readonly Color32 Back = new Color32(9, 12, 17, 190), Scale = new Color32(255, 255, 255, 38), Tick = new Color32(225, 232, 240, 210),
            Cool = new Color32(240, 244, 250, 255), Hot = new Color32(255, 70, 52, 255), RedZone = new Color32(255, 60, 46, 120), Turbo = new Color32(64, 190, 255, 255);

        public float Angle(float rpm) => Mathf.Lerp(From, To, rpm / (1000f * Mathf.Ceil(Redline / 1000f)));

        protected override void OnPopulateMesh(VertexHelper h)
        {
            h.Clear();
            Vector2 o = Vector2.zero;
            float now = Angle(Rpm), red = Angle(Shift), end = Angle(Redline);
            Disc(h, o, Radius + 16f, Back);
            Arc(h, o, Radius - 12f, Radius, From, red, Scale, Scale);
            Arc(h, o, Radius - 12f, Radius, red, end, RedZone, RedZone);
            bool high = Rpm > Shift;
            Arc(h, o, Radius - 12f, Radius, From, now, high ? Hot : new Color32(150, 165, 185, 255), high ? Hot : Cool);
            for (int k = 0; k <= Mathf.CeilToInt(Redline / 1000f) * 2; k++)
            {
                Vector2 way = Way(Angle(500f * k));
                Line(h, way * (Radius - (k % 2 == 0 ? 20f : 16f)), way * (Radius - 12f), k % 2 == 0 ? 1.2f : 0.7f, Soft, 500f * k >= Shift ? Hot : Tick);
            }
            Vector2 tip = Way(now);
            Line(h, tip * (Radius - 24f), tip * (Radius + 1f), 1.8f, Soft, high ? Hot : Cool);
            Arc(h, o, Radius + 6f, Radius + 10f, From, To, Scale, Scale);
            Arc(h, o, Radius + 6f, Radius + 10f, From, Mathf.Lerp(From, To, Boost), new Color32(40, 110, 200, 255), Turbo);
        }
    }
}
