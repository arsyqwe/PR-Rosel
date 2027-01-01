using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Grass on open ground away from the main road, around the camera, and reeds along the shores.
    /// A map of 4 m cells says where grass grows; every tuft follows from its cell, so nothing else is stored.</summary>
    public sealed class MeadowGrass : MonoBehaviour
    {
        public const int Cell = 4;
        /// <summary>Layer of small things that a lake does not mirror.</summary>
        public const int Unmirrored = 1;
        const int Side = 4, PerTile = 900;                 // cells and tufts per tile of 16 m
        const float Tile = Cell * Side;

        [SerializeField] HillRoad road;
        [Tooltip("One byte per cell: 0 bare, up to 255 full grass")]
        [SerializeField] TextAsset cells;
        [SerializeField] Vector2 from;
        [SerializeField] int columns;
        [SerializeField] Mesh tuft;
        [SerializeField] Material material;
        [SerializeField] Mesh[] patches;
        [SerializeField] Material blades;
        [Tooltip("Per tuft of reeds: foot (3), height, turn, all single precision")]
        [SerializeField] TextAsset reeds;
        [SerializeField] Mesh reed;
        [SerializeField] Material reedMaterial;
        [SerializeField] float nearRange = 16f, range = 110f, reedRange = 420f;

        readonly Dictionary<Vector2Int, Matrix4x4[]> grown = new Dictionary<Vector2Int, Matrix4x4[]>();
        readonly Matrix4x4[] stalks = new Matrix4x4[1000];
        readonly List<Matrix4x4>[] close = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
        readonly Plane[] frustum = new Plane[6];
        TuftPool<Vector2Int> pool;
        byte[] map;
        Matrix4x4[] shore;

        void OnDisable() => pool?.Release();

        void LateUpdate()
        {
            if (Camera.main != null) Draw(Camera.main, 3);
        }

        /// <summary>Draw for this frame; at most so many new tiles are worked out.</summary>
        public void Draw(Camera view, int newTiles = int.MaxValue)
        {
            map ??= cells.bytes;
            pool ??= new TuftPool<Vector2Int>(PerTile, 240);
            Vector3 eye = view.transform.position;
            GeometryUtility.CalculateFrustumPlanes(view, frustum);
            bool Seen(Vector3 p, float radius)
            {
                for (int k = 0; k < 4; k++) if (frustum[k].GetDistanceToPoint(p) < -radius) return false;
                return true;
            }
            var how = new RenderParams(material)
            {
                layer = Unmirrored, worldBounds = new Bounds(eye, Vector3.one * 2f * reedRange), receiveShadows = true, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off
            };
            int reach = Mathf.CeilToInt(range / Tile);
            var here = new Vector2Int(Mathf.FloorToInt((eye.x - from.x) / Tile), Mathf.FloorToInt((eye.z - from.y) / Tile));
            for (int ring = 0; ring <= reach; ring++)                      // from the camera outwards, so that near tiles grow first
                for (int i = -ring; i <= ring; i++)
                    for (int j = -ring; j <= ring; j += Mathf.Abs(i) == ring ? 1 : 2 * ring)
                    {
                        var at = new Vector2Int(here.x + i, here.y + j);
                        var middle = new Vector3(from.x + (at.x + 0.5f) * Tile, eye.y, from.y + (at.y + 0.5f) * Tile);
                        float away = Mathf.Max(0f, Vector3.Distance(middle, eye) - 0.7f * Tile);
                        if (away > range) continue;
                        if (!grown.TryGetValue(at, out Matrix4x4[] tufts))
                        {
                            if (newTiles-- <= 0) continue;
                            if (grown.Count > 900) grown.Clear();
                            grown[at] = tufts = Grow(at);
                        }
                        if (tufts.Length == 0) continue;
                        middle.y = tufts[0].m13;
                        if (!Seen(middle, 0.75f * Tile + 2f)) continue;
                        if (away < nearRange)
                            for (int k = 0; k < tufts.Length; k++)
                            {
                                Matrix4x4 m = tufts[k];
                                float x = m.m03 - eye.x, z = m.m23 - eye.z;
                                if (x * x + z * z < nearRange * nearRange && Seen(new Vector3(m.m03, m.m13, m.m23), 1.5f)) close[k % close.Length].Add(m);
                            }
                        // Their order is random: a part of them is as good as every second one
                        pool.Add(at, tufts, 0, away > 65f ? tufts.Length / 3 : away > 35f ? tufts.Length * 2 / 3 : tufts.Length);
                    }
            pool.Draw(how, tuft, eye, nearRange);
            how.material = blades;
            for (int k = 0; k < close.Length; k++)
            {
                for (int n = 0; n < close[k].Count; n += 1000) Graphics.RenderMeshInstanced(how, patches[k % patches.Length], 0, close[k], Mathf.Min(1000, close[k].Count - n), n);
                close[k].Clear();
            }

            shore ??= Stand();
            how.material = reedMaterial;
            how.layer = 0;
            int standing = 0;
            for (int k = 0; k < shore.Length; k++)
            {
                var p = new Vector3(shore[k].m03, shore[k].m13, shore[k].m23);
                float d = (p - eye).sqrMagnitude;
                if (d > reedRange * reedRange || d > 160f * 160f && k % 2 == 1 || !Seen(p, 3f)) continue;
                stalks[standing++] = shore[k];
                if (standing < stalks.Length) continue;
                Graphics.RenderMeshInstanced(how, reed, 0, stalks, standing);
                standing = 0;
            }
            if (standing > 0) Graphics.RenderMeshInstanced(how, reed, 0, stalks, standing);
        }

        Matrix4x4[] Stand()
        {
            var file = new float[reeds.bytes.Length / 4];
            Buffer.BlockCopy(reeds.bytes, 0, file, 0, 4 * file.Length);
            var all = new Matrix4x4[file.Length / 5];
            for (int k = 0; k < all.Length; k++)
                all[k] = Matrix4x4.TRS(new Vector3(file[5 * k], file[5 * k + 1], file[5 * k + 2]), Quaternion.Euler(0f, file[5 * k + 4], 0f), new Vector3(1.3f, file[5 * k + 3], 1.3f));
            return all;
        }

        Matrix4x4[] Grow(Vector2Int tile)
        {
            var random = new System.Random(tile.x * 73856093 ^ tile.y * 19349663);
            float R(float a, float b) => a + (b - a) * (float)random.NextDouble();
            var tufts = new List<Matrix4x4>();
            int rows = map.Length / columns;
            for (int k = 0; k < PerTile; k++)
            {
                float x = (tile.x + R(0f, 1f)) * Side, z = (tile.y + R(0f, 1f)) * Side, chance = R(0f, 255f), size = R(0f, 1f), turn = R(0f, 360f), wide = R(1.1f, 2.1f);
                int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(z);
                if (i < 0 || j < 0 || i >= columns || j >= rows || map[j * columns + i] <= chance) continue;
                x = from.x + x * Cell;
                z = from.y + z * Cell;
                if (road.ToSideRoad(x, z, out _) < 1.0) continue;
                // Lower where it is trodden or mown, taller in drifts
                float drift = Mathf.PerlinNoise(x / 19f + 500f, z / 19f + 500f), tall = Mathf.Lerp(0.14f, 0.42f, drift) * (0.7f + 0.6f * size);
                tufts.Add(Matrix4x4.TRS(new Vector3(x, (float)road.Height(x, z) - 0.03f, z), Quaternion.Euler(0f, turn, 0f), new Vector3(wide, tall, wide)));
            }
            return tufts.ToArray();
        }
    }
}
