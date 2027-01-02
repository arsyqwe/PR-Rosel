using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Two drawings over the finished picture, before glass and smoke: darkness in corners and under the car, and haze that is thicker in
    /// the valley and glows towards the sun. Takes colour and density from the fog of the scene, which only other cameras still draw.</summary>
    [ExecuteAlways]
    public sealed class Atmosphere : MonoBehaviour
    {
        [SerializeField] Material material;
        [SerializeField] Transform car;
        [Tooltip("Half width, half length and middle (z) of the car (m)")]
        [SerializeField] Vector3 shape = new Vector3(0.86f, 2.22f, -0.22f);
        [Tooltip("The haze halves about every so many metres upwards")]
        [SerializeField] float fade = 260f;
        [SerializeField, Range(0f, 1f)] float corners = 0.75f, glow = 0.55f;

        static readonly int Haze = Shader.PropertyToID("_HazeColour"), Sun = Shader.PropertyToID("_HazeSun"), SunWay = Shader.PropertyToID("_HazeSunWay"), Thick = Shader.PropertyToID("_HazeThick"),
            Car = Shader.PropertyToID("_CarInverse"), Shape = Shader.PropertyToID("_CarShape"), Corners = Shader.PropertyToID("_Corners");
        Pass pass;

        void OnEnable()
        {
            pass = new Pass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            RenderSettings.fog = true;
        }

        void Begin(ScriptableRenderContext context, Camera view)
        {
            bool mine = material != null && view.CompareTag("MainCamera");
            RenderSettings.fog = !mine;
            if (!mine) return;
            Light sun = RenderSettings.sun;
            Color light = sun != null ? sun.color.linear * sun.intensity : Color.black;
            material.SetColor(Haze, RenderSettings.fogColor.linear);
            material.SetVector(Sun, glow * (Vector4)light);
            material.SetVector(SunWay, sun != null ? -sun.transform.forward : Vector3.up);
            material.SetVector(Thick, new Vector4(RenderSettings.fogDensity, 1f / fade, 0f, 0f));
            material.SetMatrix(Car, car != null ? car.worldToLocalMatrix : Matrix4x4.Translate(Vector3.up * 1e6f));
            material.SetVector(Shape, shape);
            material.SetFloat(Corners, corners);
            pass.Material = material;
            view.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        void End(ScriptableRenderContext context, Camera view) => RenderSettings.fog = true;

        sealed class Pass : ScriptableRenderPass
        {
            public Material Material;
            sealed class Data { public Material Material; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var from = frame.Get<UniversalResourceData>();
                if (!from.cameraDepthTexture.IsValid()) return;
                using var builder = graph.AddRasterRenderPass<Data>("Atmosphere", out Data data);
                data.Material = Material;
                builder.UseTexture(from.cameraDepthTexture);
                builder.SetRenderAttachment(from.activeColorTexture, 0);
                builder.SetRenderAttachmentDepth(from.activeDepthTexture, AccessFlags.Read);
                builder.SetRenderFunc(static (Data d, RasterGraphContext c) =>
                {
                    c.cmd.DrawProcedural(Matrix4x4.identity, d.Material, 0, MeshTopology.Triangles, 3);
                    c.cmd.DrawProcedural(Matrix4x4.identity, d.Material, 1, MeshTopology.Triangles, 3);
                });
            }
        }
    }
}
