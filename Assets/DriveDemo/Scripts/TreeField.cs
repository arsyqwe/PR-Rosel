using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Trees along the road: whole models near the camera, pictures on cards farther away. Nothing is stored in the scene
    /// but one list, so thousands of trees cost little.</summary>
    public sealed class TreeField : MonoBehaviour
    {
        [Tooltip("Per tree: place (3), height, kind, turn, all single precision")]
        [SerializeField] TextAsset data;
        [Tooltip("Model per kind, 1 m high: leaves, then wood")]
        [SerializeField] Mesh[] models;
        [SerializeField] Material[] leaves, wood;
        [Tooltip("Cards per kind, 1 m high")]
        [SerializeField] Mesh[] cards;
        [SerializeField] Material picture;
        [Tooltip("Whole models up to here (m)")]
        [SerializeField] float modelRange = 160f;
        [SerializeField] float range = 3000f;
        [Tooltip("Beyond this a tree throws the shadow of its card, which looks the same from there (m)")]
        [SerializeField] float shadowRange = 60f;

        Vector4[] place;                 // middle of the tree, height
        Matrix4x4[][] trees;             // per kind
        Vector4[][] spheres;
        readonly Matrix4x4[] near = new Matrix4x4[1000], between = new Matrix4x4[1000], far = new Matrix4x4[1000];
        readonly Plane[] frustum = new Plane[6];

        void Load()
        {
            if (trees != null) return;
            int n = data.bytes.Length / 24;
            var file = new float[6 * n];
            Buffer.BlockCopy(data.bytes, 0, file, 0, 24 * n);
            var count = new int[models.Length];
            for (int i = 0; i < n; i++) count[(int)file[6 * i + 4]]++;
            trees = Array.ConvertAll(count, c => new Matrix4x4[c]);
            spheres = Array.ConvertAll(count, c => new Vector4[c]);
            Array.Clear(count, 0, count.Length);
            for (int i = 0; i < n; i++)
            {
                int k = (int)file[6 * i + 4], at = count[k]++;
                var foot = new Vector3(file[6 * i], file[6 * i + 1], file[6 * i + 2]);
                float tall = file[6 * i + 3], turn = file[6 * i + 5], wide = tall * (0.80f + 0.42f * Mathf.Repeat(turn * 0.377f, 1f));   // slender and broad ones
                trees[k][at] = Matrix4x4.TRS(foot, Quaternion.Euler(0f, turn, 0f), new Vector3(wide, tall, wide));
                spheres[k][at] = new Vector4(foot.x, foot.y + tall / 2f, foot.z, tall);
            }
        }

        void LateUpdate()
        {
            if (Camera.main != null) Draw(Camera.main);
        }

        /// <summary>Draw the trees that this camera sees, for this frame.</summary>
        public void Draw(Camera view)
        {
            Load();
            Vector3 eye = view.transform.position;
            GeometryUtility.CalculateFrustumPlanes(view, frustum);
            var bounds = new Bounds(eye, Vector3.one * 2f * range);
            for (int k = 0; k < trees.Length; k++)
            {
                RenderParams With(Material m) => new RenderParams(m) { worldBounds = bounds, receiveShadows = true, shadowCastingMode = ShadowCastingMode.On };
                RenderParams leaf = With(leaves[k]), trunk = With(wood[k]), card = With(picture);
                card.shadowCastingMode = ShadowCastingMode.Off;                          // beyond the shadow distance, or small
                RenderParams quietLeaf = leaf, quietTrunk = trunk, shade = card;
                quietLeaf.shadowCastingMode = quietTrunk.shadowCastingMode = ShadowCastingMode.Off;
                shade.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                int close = 0, middle = 0, away = 0;
                void Middle()
                {
                    if (middle == 0) return;
                    Graphics.RenderMeshInstanced(quietLeaf, models[k], 0, between, middle);
                    Graphics.RenderMeshInstanced(quietTrunk, models[k], 1, between, middle);
                    Graphics.RenderMeshInstanced(shade, cards[k], 0, between, middle);
                    middle = 0;
                }
                void Models()
                {
                    if (close == 0) return;
                    Graphics.RenderMeshInstanced(leaf, models[k], 0, near, close);
                    Graphics.RenderMeshInstanced(trunk, models[k], 1, near, close);
                    close = 0;
                }
                void Pictures()
                {
                    if (away > 0) Graphics.RenderMeshInstanced(card, cards[k], 0, far, away);
                    away = 0;
                }
                for (int i = 0; i < trees[k].Length; i++)
                {
                    Vector4 s = spheres[k][i];
                    float x = s.x - eye.x, y = s.y - eye.y, z = s.z - eye.z, d2 = x * x + y * y + z * z;
                    if (d2 > range * range) continue;
                    // Shadows of trees just outside the picture still fall into it
                    float margin = s.w + (d2 < 150f * 150f ? 25f : 0f);
                    bool seen = true;
                    for (int p = 0; p < 4 && seen; p++) seen = frustum[p].GetDistanceToPoint(new Vector3(s.x, s.y, s.z)) > -margin;
                    if (!seen) continue;
                    float reach = modelRange * Mathf.Clamp(s.w / 7f, 0.6f, 1.3f);        // small plants change sooner
                    if (d2 < reach * reach && d2 > shadowRange * shadowRange) { between[middle++] = trees[k][i]; if (middle == between.Length) Middle(); }
                    else if (d2 < reach * reach) { near[close++] = trees[k][i]; if (close == near.Length) Models(); }
                    else { far[away++] = trees[k][i]; if (away == far.Length) Pictures(); }
                }
                Models();
                Middle();
                Pictures();
            }
        }
    }
}
