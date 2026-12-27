using System.Collections.Generic;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Tufts of grass beside a HillRoad and on its median, drawn only near the camera:
    /// real blades and stones close by, pictures farther away.
    /// Every tuft has a fixed place that follows from its station, so nothing is stored.</summary>
    public sealed class RoadsideGrass : MonoBehaviour
    {
        const int Outside = 560, Median = 520;     // tufts per station: each roadside, and the median

        [SerializeField] HillRoad road;
        [SerializeField] Mesh tuft;
        [SerializeField] Material material;
        [Tooltip("Patches of real blades, in a box of 1 m, drawn up to the near range")]
        [SerializeField] Mesh[] patches;
        [SerializeField] Material blades;
        [SerializeField] Mesh[] stones;
        [SerializeField] Material stone;
        [SerializeField] float nearRange = 20f;
        [Tooltip("How far tufts are drawn (m)")]
        [SerializeField] float range = 150f;

        [SerializeField, HideInInspector] Vector2 bareFrom;
        [SerializeField, HideInInspector] int bareColumns;
        [SerializeField, HideInInspector] byte[] bareBits;       // one bit per square metre: paved, no grass

        public void KeepBare(Vector2 from, int columns, byte[] bits) => (bareFrom, bareColumns, bareBits) = (from, columns, bits);

        bool Bare(Vector2 p)
        {
            if (bareColumns == 0) return false;
            int x = Mathf.FloorToInt(p.x - bareFrom.x), at = Mathf.FloorToInt(p.y - bareFrom.y) * bareColumns + x;
            return x >= 0 && x < bareColumns && at >= 0 && at < bareBits.Length * 8 && (bareBits[at >> 3] >> (at & 7) & 1) != 0;
        }

        readonly Dictionary<int, Matrix4x4[]> grown = new Dictionary<int, Matrix4x4[]>();
        readonly Dictionary<int, Matrix4x4[]> strewn = new Dictionary<int, Matrix4x4[]>();
        readonly Matrix4x4[] batch = new Matrix4x4[1000];
        readonly List<Matrix4x4>[] close = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
        readonly Plane[] frustum = new Plane[6];
        const int Stones = 26;                    // per station, beside the tarmac

        void LateUpdate()
        {
            if (Camera.main != null) Draw(Camera.main);
        }

        public void Draw(Camera view)
        {
            if (road == null || tuft == null || material == null) return;
            Vector3 eye = view.transform.position;
            road.Locate(eye.x, eye.z, out int here, out _, out _);
            int reach = Mathf.CeilToInt(range / (float)road.Spacing), count = 0;
            var how = new RenderParams(material)
            {
                worldBounds = new Bounds(eye, Vector3.one * 2f * range), receiveShadows = true,
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off
            };
            Vector3 look = view.transform.forward;
            GeometryUtility.CalculateFrustumPlanes(view, frustum);
            Plane left = frustum[0], right = frustum[1];
            for (int i = Mathf.Max(0, here - reach); i < Mathf.Min(road.Count - 1, here + reach); i++)
            {
                Vector2 middle = road.Middle(i);
                // A station is up to 45 m wide on each side: leave it out only when all of it lies behind the camera
                if ((middle.x - eye.x) * look.x + (middle.y - eye.z) * look.z < -50f) continue;
                if (!grown.TryGetValue(i, out Matrix4x4[] tufts)) grown[i] = tufts = Grow(i);
                bool byFoot = Mathf.Abs(i - here) * (float)road.Spacing < nearRange + 8f && patches.Length > 0;
                int away = Mathf.Abs(i - here) * (int)road.Spacing, every = away > 90 ? 3 : away > 50 ? 2 : 1;      // thinner far away
                if (!byFoot)                                  // both roadsides and the median: each as a whole, in or out of the picture
                {
                    Vector2 ahead = road.Ahead(i);
                    float gap = road.HalfGap(i), ground = tufts[2 * Outside].m13;
                    for (int part = 0; part < 3; part++)
                    {
                        float off = part == 2 ? 0f : (part == 0 ? 1f : -1f) * (gap + 28f), radius = part == 2 ? gap + 4f : 26f;
                        var centre = new Vector3(middle.x + ahead.y * off, ground == 0f ? eye.y : ground, middle.y - ahead.x * off);
                        if (left.GetDistanceToPoint(centre) < -radius || right.GetDistanceToPoint(centre) < -radius) continue;
                        // Their order is random, so the first half is as good as every second one
                        for (int from = part * Outside, end = from + (part == 2 ? Median : Outside) / every; from < end;)
                        {
                            int some = Mathf.Min(end - from, batch.Length - count);
                            System.Array.Copy(tufts, from, batch, count, some);
                            from += some;
                            count += some;
                            if (count < batch.Length) continue;
                            Graphics.RenderMeshInstanced(how, tuft, 0, batch, count);
                            count = 0;
                        }
                    }
                    continue;
                }
                int n = 0;
                foreach (Matrix4x4 m in tufts)
                {
                    if (++n % every != 0) continue;
                    if ((m.m03 - eye.x) * look.x + (m.m13 - eye.y) * look.y + (m.m23 - eye.z) * look.z < -1.5f) continue;
                    var foot = new Vector3(m.m03, m.m13, m.m23);
                    if (left.GetDistanceToPoint(foot) < -1.5f || right.GetDistanceToPoint(foot) < -1.5f) continue;     // beside the picture
                    if (byFoot && (new Vector2(m.m03 - eye.x, m.m23 - eye.z)).sqrMagnitude < nearRange * nearRange)
                    {
                        close[n % patches.Length].Add(m);
                        continue;
                    }
                    batch[count++] = m;
                    if (count < batch.Length) continue;
                    Graphics.RenderMeshInstanced(how, tuft, 0, batch, count);
                    count = 0;
                }
            }
            if (count > 0) Graphics.RenderMeshInstanced(how, tuft, 0, batch, count);
            how.material = blades;
            for (int k = 0; k < patches.Length; k++)
            {
                for (int from = 0; from < close[k].Count; from += 1000)
                    Graphics.RenderMeshInstanced(how, patches[k], 0, close[k], Mathf.Min(1000, close[k].Count - from), from);
                close[k].Clear();
            }
            how.material = stone;
            for (int i = Mathf.Max(0, here - 9); stones.Length > 0 && i < Mathf.Min(road.Count - 1, here + 9); i++)
            {
                if (!strewn.TryGetValue(i, out Matrix4x4[] s)) strewn[i] = s = Strew(i);
                Graphics.RenderMeshInstanced(how, stones[i % stones.Length], 0, s);
            }
        }

        Matrix4x4[] Strew(int station)
        {
            var random = new System.Random(station * 104729 + 7);
            float R(float from, float to) => from + (to - from) * (float)random.NextDouble();
            var s = new Matrix4x4[Stones];
            Vector2 ahead = road.Ahead(station);
            for (int k = 0; k < Stones; k++)
            {
                float side = k % 2 == 0 ? 1f : -1f, d = side * (road.HalfGap(station) + road.OuterEdge(station, (int)side) - 0.35f + 2.2f * R(0f, 1f) * R(0f, 1f));
                Vector2 p = road.Middle(station) + new Vector2(ahead.y, -ahead.x) * d + ahead * R(0f, (float)road.Spacing);
                if (road.ToSideRoad(p.x, p.y, out _) < 0.2) continue;
                float size = 0.03f + 0.13f * R(0f, 1f) * R(0f, 1f) * R(0f, 1f);
                s[k] = Matrix4x4.TRS(new Vector3(p.x, (float)road.Height(p.x, p.y) - 0.15f * size, p.y), Quaternion.Euler(R(-20f, 20f), R(0f, 360f), R(-20f, 20f)), Vector3.one * size);
            }
            return s;
        }

        Matrix4x4[] Grow(int station)
        {
            var random = new System.Random(station * 7919 + 13);
            float R(float from, float to) => from + (to - from) * (float)random.NextDouble();
            var tufts = new Matrix4x4[2 * Outside + Median];
            Vector2 ahead = road.Ahead(station);
            float gap = road.HalfGap(station), middle = Mathf.Max(0f, gap + HillRoad.InnerRail - 0.2f);
            bool bare = road.EdgeAt(station, 1, false) == HillRoad.Edge.Steel;   // between two rails lies sandy soil
            for (int k = 0; k < tufts.Length; k++)
            {
                bool median = k >= 2 * Outside;
                if (median && bare && k % 5 > 0) continue;
                float far = R(0f, 1f);
                float d = median ? R(-middle, middle) : (k < Outside ? 1f : -1f) * (gap + road.OuterEdge(station, k < Outside ? 1 : -1) + 0.5f + 44f * far * far);
                Vector2 p = road.Middle(station) + new Vector2(ahead.y, -ahead.x) * d + ahead * R(0f, (float)road.Spacing);
                if (road.ToSideRoad(p.x, p.y, out _) < 0.8 || !median && Bare(p)) continue;   // an empty matrix draws nothing
                float tall = median ? 0.12f + 0.34f * R(0f, 1f) * R(0f, 1f) : R(0.22f, 0.52f) * (1f - 0.6f * far);
                tufts[k] = Matrix4x4.TRS(new Vector3(p.x, (float)road.Height(p.x, p.y) - 0.04f, p.y),
                    Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(R(1.1f, 2.1f), tall, R(1.1f, 2.1f)));
            }
            return tufts;
        }
    }
}
