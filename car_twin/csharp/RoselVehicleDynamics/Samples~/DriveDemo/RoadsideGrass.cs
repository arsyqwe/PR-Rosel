using System.Collections.Generic;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Tufts of grass beside a HillRoad and on its median, drawn only near the camera.
    /// Every tuft has a fixed place that follows from its station, so nothing is stored.</summary>
    public sealed class RoadsideGrass : MonoBehaviour
    {
        const int Outside = 300, Median = 110;     // tufts per station: each roadside, and the median

        [SerializeField] HillRoad road;
        [SerializeField] Mesh tuft;
        [SerializeField] Material material;
        [Tooltip("How far tufts are drawn (m)")]
        [SerializeField] float range = 150f;

        readonly Dictionary<int, Matrix4x4[]> grown = new Dictionary<int, Matrix4x4[]>();
        readonly Matrix4x4[] batch = new Matrix4x4[1000];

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
            for (int i = Mathf.Max(0, here - reach); i < Mathf.Min(road.Count - 1, here + reach); i++)
            {
                if (!grown.TryGetValue(i, out Matrix4x4[] tufts)) grown[i] = tufts = Grow(i);
                foreach (Matrix4x4 m in tufts)
                {
                    batch[count++] = m;
                    if (count < batch.Length) continue;
                    Graphics.RenderMeshInstanced(how, tuft, 0, batch, count);
                    count = 0;
                }
            }
            if (count > 0) Graphics.RenderMeshInstanced(how, tuft, 0, batch, count);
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
                float d = median ? R(-middle, middle) : (k < Outside ? 1f : -1f) * (gap + road.OuterEdge(station, k < Outside ? 1 : -1) + 0.5f + 24f * far * far);
                Vector2 p = road.Middle(station) + new Vector2(ahead.y, -ahead.x) * d + ahead * R(0f, (float)road.Spacing);
                if (road.ToSideRoad(p.x, p.y, out _) < 0.8) continue;   // an empty matrix draws nothing
                float tall = median ? R(0.15f, 0.35f) : R(0.22f, 0.52f);
                tufts[k] = Matrix4x4.TRS(new Vector3(p.x, (float)road.Height(p.x, p.y) - 0.04f, p.y),
                    Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(R(1.1f, 2.1f), tall, R(1.1f, 2.1f)));
            }
            return tufts;
        }
    }
}
