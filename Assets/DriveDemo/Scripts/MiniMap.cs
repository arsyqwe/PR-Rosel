using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Round map that turns with the car: the main road, side roads and lakes, drawn from the same data as the scene.
    /// The lines around the car are worked out again only after some way; in between the sheet is moved and turned.</summary>
    public sealed class MiniMap : MonoBehaviour
    {
        const float Radius = 112f, Ahead = 34f;                    // size on the screen; the car sits this much below the middle
        sealed class Way { public Vector2[] At; public float Half; public int Kind; public Vector2 Middle; public float Reach; }

        static readonly Color32 Land = new Color32(20, 26, 32, 225), Lake = new Color32(44, 92, 138, 255), Shut = new Color32(96, 106, 118, 255),
            Open = new Color32(222, 228, 236, 255), Main = new Color32(255, 196, 74, 255), Me = new Color32(255, 74, 58, 255);

        /// <summary>The lakes of the scene, if it has any; set by what draws them.</summary>
        public static Renderer[] Water;

        readonly List<Way> ways = new List<Way>();
        readonly List<Vector2> water = new List<Vector2>();        // three corners each
        Transform car;
        RectTransform turn, sheet, north;
        Sketch lines;
        float range = 240f, drawnRange;
        Vector2 origin = Vector2.positiveInfinity;

        public bool Empty => ways.Count == 0;

        public void Build(Transform target)
        {
            car = target;
            Collect();
            T Part<T>(string name, Transform under, float size) where T : Graphic
            {
                T g = new GameObject(name, typeof(RectTransform)).AddComponent<T>();
                g.transform.SetParent(under, false);
                g.rectTransform.sizeDelta = Vector2.one * size;
                g.raycastTarget = false;
                return g;
            }
            Plate disc = Part<Plate>("Land", transform, 2f * Radius);
            disc.Round = Radius;
            disc.color = Land;
            disc.gameObject.AddComponent<Mask>();
            turn = new GameObject("Turn", typeof(RectTransform)).GetComponent<RectTransform>();
            turn.SetParent(disc.transform, false);
            turn.sizeDelta = Vector2.zero;
            turn.anchoredPosition = new Vector2(0f, -Ahead);
            lines = Part<Sketch>("Lines", turn, 0f);
            lines.Draw = Lines;
            sheet = lines.rectTransform;
            Part<Sketch>("Rim", transform, 2f * Radius).Draw = (s, h) =>
            {
                s.Arc(h, Vector2.zero, Radius - 1f, Radius + 3f, 0f, 360f, new Color32(9, 12, 17, 255), new Color32(9, 12, 17, 255));
                s.Arc(h, Vector2.zero, Radius + 1.5f, Radius + 3f, 0f, 360f, new Color32(255, 255, 255, 70), new Color32(255, 255, 255, 70));
                var o = new Vector2(0f, -Ahead);
                foreach (var (size, c) in new[] { (1.35f, new Color32(9, 12, 17, 255)), (1f, Me) })
                {
                    Sketch.Triangle(h, o + new Vector2(0f, 13f) * size, o + new Vector2(8.5f, -9f) * size, o + new Vector2(0f, -4.5f) * size, c);
                    Sketch.Triangle(h, o + new Vector2(0f, 13f) * size, o + new Vector2(0f, -4.5f) * size, o + new Vector2(-8.5f, -9f) * size, c);
                }
            };
            north = Part<Sketch>("North", transform, 20f).rectTransform;
            north.GetComponent<Sketch>().Draw = (s, h) =>
            {
                s.Disc(h, Vector2.zero, 10f, new Color32(9, 12, 17, 235));
                foreach (var (a, b) in new[] { (new Vector2(-3.2f, -4.5f), new Vector2(-3.2f, 4.5f)), (new Vector2(-3.2f, 4.5f), new Vector2(3.2f, -4.5f)), (new Vector2(3.2f, -4.5f), new Vector2(3.2f, 4.5f)) })
                    Sketch.Line(h, a, b, 0.7f, s.Rim, Color.white);
            };
            Place(0f, 0f);
        }

        void Collect()
        {
            JoinedRoad joined = FindFirstObjectByType<JoinedRoad>();
            foreach (HillRoad road in FindObjectsByType<HillRoad>(FindObjectsSortMode.None))
            {
                bool Here(Vector2 p) => joined == null || joined.On(p.x) == road;
                HillRoad.SideRoad[] others = road.SideRoads;       // loads the road, before its points are counted
                for (int side = -1; side <= 1; side += 2)
                {
                    var at = new List<Vector2>();
                    for (int i = 0; i < road.Count; i++)
                    {
                        Vector2 a = road.Ahead(i), p = road.Middle(i) + new Vector2(a.y, -a.x) * (side * road.HalfGap(i));
                        if (Here(p)) at.Add(p);
                    }
                    Add(at, HillRoad.Lane, 2);
                }
                foreach (HillRoad.SideRoad s in others)
                    if (s.At.Length > 1 && Here(s.At[s.At.Length / 2])) Add(s.At, s.Half[0], s.Closed ? 0 : 1);
            }
            ways.Sort((a, b) => a.Kind.CompareTo(b.Kind));         // the main road lies on top
            if (Water == null) return;
            foreach (Renderer l in Water)
            {
                Mesh m = l.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] p = m.vertices;
                foreach (int k in m.triangles)
                {
                    Vector3 w = l.transform.TransformPoint(p[k]);
                    water.Add(new Vector2(w.x, w.z));
                }
            }
        }

        /// <summary>Leaves out points on nearly straight pieces and cuts long roads into short ones.</summary>
        void Add(IReadOnlyList<Vector2> at, float half, int kind)
        {
            var kept = new List<Vector2>();
            void Done()
            {
                if (kept.Count > 1)
                {
                    Vector2 low = kept[0], high = kept[0];
                    foreach (Vector2 p in kept) { low = Vector2.Min(low, p); high = Vector2.Max(high, p); }
                    ways.Add(new Way { At = kept.ToArray(), Half = half, Kind = kind, Middle = (low + high) / 2f, Reach = (high - low).magnitude / 2f });
                }
            }
            for (int i = 0; i < at.Count; i++)
            {
                if (i > 0 && i < at.Count - 1)
                {
                    Vector2 before = at[i] - kept[kept.Count - 1], after = at[i + 1] - at[i];
                    float step = before.magnitude;
                    if (step < 4f || step < 60f && Vector2.Angle(before, after) * step < 90f) continue;       // less than about 0.8 m beside the line
                }
                kept.Add(at[i]);
                if (kept.Count < 24) continue;
                Done();
                kept = new List<Vector2> { at[i] };
            }
            Done();
        }

        void Lines(Sketch s, VertexHelper h)
        {
            float unit = drawnRange / Radius, soft = unit * s.Rim * sheet.localScale.x, seen = 1.5f * drawnRange + 130f;      // soft: one pixel in metres
            for (int k = 0; k + 2 < water.Count; k += 3)
                if ((water[k] - origin).sqrMagnitude < seen * seen || (water[k + 1] - origin).sqrMagnitude < seen * seen)
                    Sketch.Triangle(h, water[k] - origin, water[k + 1] - origin, water[k + 2] - origin, Lake);
            foreach (Way w in ways)
            {
                float far = seen + w.Reach;
                if ((w.Middle - origin).sqrMagnitude > far * far) continue;
                float half = Mathf.Max(w.Half, unit * (w.Kind == 2 ? 1.6f : w.Kind == 1 ? 1.3f : 0.7f));
                for (int k = 1; k < w.At.Length && h.currentVertCount < 64000; k++)
                    Sketch.Line(h, w.At[k - 1] - origin, w.At[k] - origin, half, soft, w.Kind == 2 ? Main : w.Kind == 1 ? Open : Shut);
            }
        }

        /// <summary>speed in m/s: faster, the map shows more.</summary>
        public void Place(float speed, float seconds)
        {
            var here = new Vector2(car.position.x, car.position.z);
            float want = Mathf.Lerp(200f, 620f, Mathf.InverseLerp(8f, 40f, speed));
            range = seconds <= 0f ? want : Mathf.Lerp(range, want, 1f - Mathf.Exp(-1.2f * seconds));
            sheet.localScale = Vector3.one * (Radius / range);
            if (float.IsInfinity(origin.x) || (here - origin).sqrMagnitude > 90f * 90f || range > 1.12f * drawnRange || range < 0.88f * drawnRange)
            {
                origin = here;
                drawnRange = range;
                lines.SetVerticesDirty();
            }
            float heading = car.eulerAngles.y;
            turn.localRotation = Quaternion.Euler(0f, 0f, heading);
            sheet.anchoredPosition = (origin - here) * (Radius / range);
            Vector2 up = Drawn.Way(-heading) * (Radius + 1f);
            north.anchoredPosition = up;
        }
    }
}
