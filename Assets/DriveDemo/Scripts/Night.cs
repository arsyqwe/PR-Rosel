using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Day, early morning and night (key N goes from one to the next). Early in the morning and at night street lamps, windows and the lights of
    /// the car are on. Only the lamps nearest to the camera are real lights, the others are bright spots. Brightness, colour and range are estimates.</summary>
    [DefaultExecutionOrder(150)]                               // after the chase camera
    public sealed class Night : MonoBehaviour
    {
        public enum Hour { Day, Dawn, Night }

        /// <summary>Sky and light of one time of day.</summary>
        [Serializable]
        public sealed class Look
        {
            public Material sky;
            public Texture mirrored;
            public Vector3 sunlight = Vector3.down;            // way the light goes
            public Color sun, above, side, ground, haze;
            public float strength, thick, mirror = 1f;
            [Tooltip("Share of the light worked out for the day that is missing")]
            public Color dim;
            [Tooltip("How much of the lamps shows, 0 = off")]
            public float lamps;
        }

        public Look[] looks = new Look[3];
        [SerializeField] Hour start = Hour.Day;
        [SerializeField] Light sun;
        [Tooltip("Per lamp: place (3), kind (0: road, 1: street), single precision")]
        [SerializeField] TextAsset lamps;
        [SerializeField] Material roadGlow, streetGlow;
        [Tooltip("Windows with a curtain: somebody is at home")]
        [SerializeField] Renderer[] windows;
        [SerializeField] Light[] headlights;
        [SerializeField] CarDetails car;
        [SerializeField] int most = 56;
        [SerializeField] float lit = 260f, seen = 3200f;

        static readonly int Dark = Shader.PropertyToID("_RoselNight"), Dim = Shader.PropertyToID("_RoselDim"), Emission = Shader.PropertyToID("_EmissionColor");
        static readonly Color RoadLight = new Color(1f, 0.72f, 0.42f), StreetLight = new Color(1f, 0.84f, 0.62f);

        Vector4[] places;
        Light[] pool;
        float[] order;
        int[] index;
        readonly List<Matrix4x4>[] spots = { new List<Matrix4x4>(), new List<Matrix4x4>() };
        Mesh card;

        public Hour Now { get; private set; }

        void Start() => Set(start);

        void OnDestroy()
        {
            Shader.SetGlobalFloat(Dark, 0f);
            Shader.SetGlobalColor(Dim, Color.clear);
        }

        void Update()
        {
            if (Keyboard.current != null && Keyboard.current[Key.N].wasPressedThisFrame) Set((Hour)(((int)Now + 1) % 3));
        }

        void LateUpdate()
        {
            if (Camera.main != null) Draw(Camera.main);
        }

        public void Set(Hour hour)
        {
            Now = hour;
            Look l = looks[(int)hour];
            bool on = l.lamps > 0f;
            Shader.SetGlobalFloat(Dark, l.lamps);
            Shader.SetGlobalColor(Dim, l.dim);
            sun.color = l.sun;
            sun.intensity = l.strength;
            sun.transform.rotation = Quaternion.LookRotation(l.sunlight);
            RenderSettings.skybox = l.sky;
            RenderSettings.customReflectionTexture = l.mirrored;
            RenderSettings.reflectionIntensity = l.mirror;
            RenderSettings.ambientSkyColor = l.above;
            RenderSettings.ambientEquatorColor = l.side;
            RenderSettings.ambientGroundColor = l.ground;
            RenderSettings.fogColor = l.haze;
            RenderSettings.fogDensity = l.thick;
            foreach (Light h in headlights) if (h != null) h.enabled = on;
            if (car != null) car.Lit = on;
            var glow = new MaterialPropertyBlock();
            for (int k = 0; k < windows.Length; k++)
            {
                if (windows[k] == null) continue;
                glow.SetColor(Emission, l.lamps * new Color(0.62f, 0.40f, 0.19f) * (0.75f + 0.5f * Mathf.Repeat(k * 0.618f, 1f)));
                windows[k].SetPropertyBlock(glow);
            }
            if (!on && pool != null) foreach (Light p in pool) p.enabled = false;
        }

        void Load()
        {
            if (places != null) return;
            var file = new float[lamps.bytes.Length / 4];
            Buffer.BlockCopy(lamps.bytes, 0, file, 0, 4 * file.Length);
            places = new Vector4[file.Length / 4];
            for (int k = 0; k < places.Length; k++) places[k] = new Vector4(file[4 * k], file[4 * k + 1], file[4 * k + 2], file[4 * k + 3]);
            order = new float[places.Length];
            index = new int[places.Length];
            pool = new Light[Mathf.Min(most, places.Length)];
            for (int k = 0; k < pool.Length; k++)
            {
                Light l = pool[k] = new GameObject("Lamp light") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Light>();
                l.transform.SetParent(transform, false);
                l.type = LightType.Spot;
                l.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                l.shadows = LightShadows.None;
            }
            card = new Mesh { name = "Glow", hideFlags = HideFlags.HideAndDontSave };
            card.SetVertices(new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) });
            card.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        }

        /// <summary>Hand the lights to the nearest lamps and draw the bright spots, for this frame.</summary>
        public void Draw(Camera view)
        {
            if (looks[(int)Now].lamps <= 0f) return;
            Load();
            Vector3 eye = view.transform.position, ahead = view.transform.forward;
            foreach (List<Matrix4x4> l in spots) l.Clear();
            for (int k = 0; k < places.Length; k++)
            {
                Vector3 to = (Vector3)places[k] - eye;
                float away = to.magnitude;
                index[k] = k;
                order[k] = Vector3.Dot(to, ahead) < -20f ? 3f * away + 60f : away;          // behind the camera only the closest count
                if (away < seen && Vector3.Dot(to, ahead) > 0f) spots[(int)places[k].w].Add(Matrix4x4.Translate(places[k]));
            }
            Array.Sort(order, index);
            float end = Mathf.Min(lit, pool.Length < order.Length ? order[pool.Length] : lit);
            for (int n = 0; n < pool.Length; n++)
            {
                Light l = pool[n];
                float fade = Mathf.Clamp01((end - order[n]) / (0.25f * end));                // no lamp jumps on: the last ones are dim
                l.enabled = fade > 0f;
                if (!l.enabled) continue;
                Vector4 p = places[index[n]];
                bool road = p.w < 0.5f;
                l.transform.position = p;
                l.color = road ? RoadLight : StreetLight;
                l.intensity = fade * (road ? 270f : 120f);
                l.range = road ? 34f : 24f;
                l.spotAngle = road ? 150f : 156f;
                l.innerSpotAngle = 70f;
            }
            for (int kind = 0; kind < 2; kind++)
            {
                var how = new RenderParams(kind == 0 ? roadGlow : streetGlow) { worldBounds = new Bounds(eye, Vector3.one * 2f * seen), shadowCastingMode = ShadowCastingMode.Off };
                for (int n = 0; n < spots[kind].Count; n += 1000) Graphics.RenderMeshInstanced(how, card, 0, spots[kind], Mathf.Min(1000, spots[kind].Count - n), n);
            }
        }
    }
}
