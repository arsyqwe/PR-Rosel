using System;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Smoke and black marks where a tire slides over tarmac. Only shows what the model does.</summary>
    [RequireComponent(typeof(VehicleBridge))]
    public sealed class TireEffects : MonoBehaviour
    {
        const int Segments = 2000;           // of skid mark, all wheels together; the oldest disappear first
        const float SegmentLength = 0.25f;   // m
        const float MarkFrom = 1.0f, SmokeFrom = 3.0f;   // m/s of sliding (judgement)

        [Tooltip("Transparent material that shows vertex colours")]
        [SerializeField] Material markMaterial, smokeMaterial;

        VehicleBridge bridge;
        ParticleSystem smoke;
        Mesh marks;
        readonly Vector3[] vertices = new Vector3[Segments * 4];
        readonly Color[] colors = new Color[Segments * 4];
        readonly Vector3[] lastLeft = new Vector3[4], lastRight = new Vector3[4], lastAt = new Vector3[4];
        readonly bool[] marking = new bool[4];
        readonly float[] owed = new float[4];   // smoke puffs not yet sent out
        int next;

        public int MarkCount { get; private set; }
        public int SmokeCount => smoke == null ? 0 : smoke.particleCount;

        void Awake() => Prepare();
        void LateUpdate() => Show(Time.deltaTime);

        public void Prepare()
        {
            bridge = GetComponent<VehicleBridge>();
            if (markMaterial == null || smokeMaterial == null) { enabled = false; return; }

            var triangles = new int[Segments * 6];
            for (int i = 0; i < Segments; i++)
            {
                int v = 4 * i, t = 6 * i;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            marks = new Mesh { name = "Skid marks" };
            marks.MarkDynamic();
            marks.vertices = vertices;
            marks.colors = colors;
            marks.triangles = triangles;
            marks.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
            var ground = new GameObject("Skid marks");   // in the world, not on the car
            ground.AddComponent<MeshFilter>().sharedMesh = marks;
            MeshRenderer r = ground.AddComponent<MeshRenderer>();
            r.sharedMaterial = markMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var o = new GameObject("Tire smoke");
            smoke = o.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = smoke.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;
            main.playOnAwake = false;
            main.gravityModifier = -0.02f;               // warm smoke rises
            ParticleSystem.EmissionModule emission = smoke.emission;
            emission.enabled = false;                    // sent out by hand below
            ParticleSystem.SizeOverLifetimeModule size = smoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.3f, 1f, 1f));
            ParticleSystem.ColorOverLifetimeModule fade = smoke.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            o.GetComponent<ParticleSystemRenderer>().sharedMaterial = smokeMaterial;
            smoke.Play();
        }

        public void Show(float frameTime)
        {
            VehicleSimulation sim = bridge == null ? null : bridge.Simulation;
            if (sim == null || marks == null) return;
            double[] s = sim.State;
            bool changed = false;
            for (int i = 0; i < 4; i++)
            {
                // Speed of the tread over the road
                double vx = s[FourWheelModel.VX] - sim.Model.WheelY[i] * s[FourWheelModel.R];
                double vy = s[FourWheelModel.VY] + sim.Model.WheelX[i] * s[FourWheelModel.R];
                double angle = sim.Telemetry.steerAngle[i];
                double along = vx * Math.Cos(angle) + vy * Math.Sin(angle) - s[FourWheelModel.W + i] * sim.Model.Tires[i].radius;
                double across = -vx * Math.Sin(angle) + vy * Math.Cos(angle);
                float slide = (float)Math.Sqrt(along * along + across * across);
                float load = Mathf.Clamp01((float)sim.Telemetry.Fz[i] / 4000f);
                bool tarmac = sim.Telemetry.groundGrip[i] > 0.7;

                float width = i < 2 ? 0.255f : 0.285f;   // m, tire sizes of the C 63 S
                Vector3 at = transform.TransformPoint(new Vector3(-(float)sim.Model.WheelY[i], 0f, (float)sim.Model.WheelX[i]));
                at.y += 0.02f;
                changed |= Mark(i, at, width, tarmac ? load * Mathf.InverseLerp(MarkFrom, 3f * MarkFrom, slide) : 0f);

                float thick = tarmac ? load * Mathf.InverseLerp(SmokeFrom, 4f * SmokeFrom, slide) : 0f;
                owed[i] = thick <= 0f ? 0f : owed[i] + 45f * thick * frameTime;
                for (; owed[i] >= 1f; owed[i] -= 1f)
                    smoke.Emit(new ParticleSystem.EmitParams
                    {
                        position = at + UnityEngine.Random.insideUnitSphere * 0.15f + Vector3.up * 0.1f,
                        velocity = transform.forward * (float)(0.15 * vx) + UnityEngine.Random.insideUnitSphere * 0.7f + Vector3.up * 0.5f,
                        startLifetime = UnityEngine.Random.Range(1.2f, 2.4f),
                        startSize = UnityEngine.Random.Range(1.4f, 2.8f),
                        rotation = UnityEngine.Random.Range(0f, 360f),
                        startColor = new Color(0.86f, 0.86f, 0.88f, 0.15f + 0.30f * thick)
                    }, 1);
            }
            if (!changed) return;
            marks.vertices = vertices;
            marks.colors = colors;
        }

        /// <summary>Add a piece of mark once the wheel has moved far enough.</summary>
        bool Mark(int i, Vector3 at, float width, float dark)
        {
            if (dark <= 0f) { marking[i] = false; return false; }
            Vector3 moved = at - lastAt[i];
            if (marking[i] && moved.sqrMagnitude < SegmentLength * SegmentLength) return false;
            if (marking[i] && moved.sqrMagnitude > 25f) marking[i] = false;   // the car was put back to the start
            Vector3 side = marking[i] && moved != Vector3.zero ? Vector3.Cross(Vector3.up, moved).normalized : transform.right;
            Vector3 left = at - side * (0.5f * width), right = at + side * (0.5f * width);
            bool add = marking[i];
            if (add)
            {
                int v = 4 * next;
                vertices[v] = lastLeft[i]; vertices[v + 1] = lastRight[i]; vertices[v + 2] = left; vertices[v + 3] = right;
                for (int k = 0; k < 4; k++) colors[v + k] = new Color(0.02f, 0.02f, 0.02f, 0.75f * dark);
                next = (next + 1) % Segments;
                MarkCount = Math.Min(MarkCount + 1, Segments);
            }
            lastLeft[i] = left; lastRight[i] = right; lastAt[i] = at;
            marking[i] = true;
            return add;
        }
    }
}
