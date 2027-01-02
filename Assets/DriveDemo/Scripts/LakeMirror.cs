using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>What the lake mirrors: the scene drawn once more from below the water, at a part of the size and without shadows.
    /// Only while water is near and in view.</summary>
    [DefaultExecutionOrder(200)]                               // after the chase camera
    public sealed class LakeMirror : MonoBehaviour
    {
        [SerializeField] Renderer[] lakes;
        [Tooltip("Metres to the shore; farther away the water shows the plain sky")]
        [SerializeField] float reach = 240f;
        [SerializeField, Range(0.2f, 1f)] float size = 0.5f;

        static readonly int Picture = Shader.PropertyToID("_LakeMirror"), Level = Shader.PropertyToID("_LakeMirrorLevel");
        const float Apart = 9f;                                // metres between the places of the water that are looked at
        const int Keep = 90;                                   // frames that the mirror goes on after the last water was seen
        readonly Plane[] frustum = new Plane[6];
        readonly List<Vector3> shown = new List<Vector3>();    // places of the water within reach
        Vector3[] water;
        GroundSurface hills;
        Vector3 before = Vector3.positiveInfinity;
        int next, left;
        float strength;
        bool jumped;
        Camera mirror;
        RenderTexture picture;

        void OnEnable() => MiniMap.Water = lakes;

        void LateUpdate()
        {
            if (Camera.main != null) Place(Camera.main);
        }

        void OnDisable()
        {
            MiniMap.Water = null;
            Shader.SetGlobalVector(Level, Vector4.zero);
            if (mirror != null) mirror.enabled = false;
        }

        void OnDestroy()
        {
            if (picture != null) picture.Release();
        }

        /// <summary>Is any water in the picture and not behind a hill? Looks at a few places each frame, at many after a jump.</summary>
        bool Seen(Vector3 eye)
        {
            if (water == null)
            {
                hills = FindFirstObjectByType<JoinedRoad>();
                if (hills == null) hills = FindFirstObjectByType<HillRoad>();
                var places = new List<Vector3>();
                var random = new System.Random(5);
                foreach (Renderer l in lakes)
                {
                    Mesh m = l.GetComponent<MeshFilter>().sharedMesh;
                    Vector3[] at = m.vertices;
                    int[] t = m.triangles;
                    double due = 0.5;
                    for (int k = 0; k < t.Length; k += 3)
                    {
                        Vector3 a = l.transform.TransformPoint(at[t[k]]), u = l.transform.TransformPoint(at[t[k + 1]]) - a, v = l.transform.TransformPoint(at[t[k + 2]]) - a;
                        for (due += Vector3.Cross(u, v).magnitude / (2f * Apart * Apart); due >= 1.0; due--)
                        {
                            float p = (float)random.NextDouble(), q = (float)random.NextDouble();
                            if (p + q > 1f) (p, q) = (1f - p, 1f - q);
                            places.Add(a + p * u + q * v);
                        }
                    }
                }
                for (int k = places.Count - 1; k > 0; k--) { int j = random.Next(k + 1); (places[k], places[j]) = (places[j], places[k]); }
                water = places.ToArray();
            }
            int looks = 6;
            float moved = (eye - before).sqrMagnitude;
            if (moved > 15f * 15f)
            {
                if (moved > 60f * 60f) (looks, left, jumped) = (400, 0, true);
                before = eye;
                shown.Clear();
                foreach (Vector3 p in water) if ((p - eye).sqrMagnitude < 2.2f * reach * reach) shown.Add(p);
            }
            left--;
            for (int tries = 0; tries < shown.Count && looks > 0; tries++)
            {
                Vector3 p = shown[next = (next + 1) % shown.Count];
                bool inside = true;
                for (int k = 0; k < 4 && inside; k++) inside = frustum[k].GetDistanceToPoint(p) > 0f;
                if (!inside) continue;
                looks--;
                bool free = true;
                for (float t = 0.04f; t < 0.97f && free; t += 0.06f)
                {
                    Vector3 on = Vector3.Lerp(eye, p, t);
                    free = hills == null || hills.Height(on.x, on.z) < on.y;
                }
                if (!free) continue;
                left = Keep;
                break;
            }
            return left > 0;
        }

        /// <summary>Puts the mirrored camera in place; it draws by itself before the main camera. Returns null where no water is in view.</summary>
        public Camera Place(Camera eye)
        {
            GeometryUtility.CalculateFrustumPlanes(eye, frustum);
            Renderer lake = null;
            float best = reach;
            foreach (Renderer l in lakes)
            {
                Bounds b = l.bounds;
                float away = Mathf.Sqrt(b.SqrDistance(eye.transform.position));
                if (away < best && eye.transform.position.y > b.center.y + 0.1f && GeometryUtility.TestPlanesAABB(frustum, b)) (lake, best) = (l, away);
            }
            bool seen = lake != null && Seen(eye.transform.position);
            strength = jumped ? seen ? 1f : 0f : Mathf.MoveTowards(strength, seen ? 1f : 0f, 0.05f);
            jumped = false;
            if (lake == null || !seen && strength <= 0f)
            {
                OnDisable();
                return null;
            }
            float level = lake.bounds.center.y;
            int width = Mathf.Max(64, (int)(eye.pixelWidth * size)), height = Mathf.Max(64, (int)(eye.pixelHeight * size));
            if (picture == null || picture.width != width || picture.height != height)
            {
                if (picture != null) picture.Release();
                picture = new RenderTexture(width, height, 24, RenderTextureFormat.DefaultHDR) { name = "Lake mirror", useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            }
            if (mirror == null)
            {
                mirror = new GameObject("Lake mirror") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>();
                UniversalAdditionalCameraData data = mirror.GetUniversalAdditionalCameraData();
                data.renderShadows = false;
                data.renderPostProcessing = false;
                data.requiresColorOption = data.requiresDepthOption = CameraOverrideOption.Off;
            }
            mirror.CopyFrom(eye);
            mirror.depth = eye.depth - 1f;
            mirror.targetTexture = picture;
            mirror.allowMSAA = false;
            mirror.cullingMask = eye.cullingMask & ~(1 << MeadowGrass.Unmirrored);
            mirror.enabled = true;
            // Turned upside down instead of mirrored, so that faces keep their winding; the shader turns the picture back
            Transform t = eye.transform;
            Vector3 Flip(Vector3 v) => new Vector3(v.x, -v.y, v.z);
            Vector3 at = t.position;
            mirror.transform.SetPositionAndRotation(new Vector3(at.x, 2f * level - at.y, at.z), Quaternion.LookRotation(Flip(t.forward), -Flip(t.up)));
            mirror.ResetWorldToCameraMatrix();
            mirror.projectionMatrix = eye.projectionMatrix;
            // Nothing below the water: the near plane of the picture lies in its surface
            Matrix4x4 view = mirror.worldToCameraMatrix;
            Vector3 point = view.MultiplyPoint(new Vector3(at.x, level - 0.05f, at.z)), up = view.MultiplyVector(Vector3.up).normalized;
            mirror.projectionMatrix = eye.CalculateObliqueMatrix(new Vector4(up.x, up.y, up.z, -Vector3.Dot(point, up)));
            Shader.SetGlobalTexture(Picture, picture);
            Shader.SetGlobalVector(Level, new Vector4(level, 1f, strength * Mathf.Clamp01((reach - best) / 60f), 0f));
            return mirror;
        }
    }
}
