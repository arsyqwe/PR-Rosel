using System.Collections.Generic;
using System.IO;
using System.Text;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>The car model: meshes from Art/Car.bytes (made by Tools/art/build_car.py) and their materials.</summary>
public static partial class DriveDemoScene
{
    static Dictionary<string, (Mesh mesh, string[] materials)> CarMeshes()
    {
        var result = new Dictionary<string, (Mesh, string[])>();
        using var file = new BinaryReader(File.OpenRead(Art + "/Car.bytes"));
        string Text() => Encoding.ASCII.GetString(file.ReadBytes(file.ReadInt32()));
        for (int groups = file.ReadInt32(); groups > 0; groups--)
        {
            string name = Text();
            var materials = new string[file.ReadInt32()];
            var at = new List<Vector3>();
            var normals = new List<Vector3>();
            var parts = new List<int[]>();
            for (int m = 0; m < materials.Length; m++)
            {
                materials[m] = Text();
                int first = at.Count, points = file.ReadInt32(), corners = file.ReadInt32();
                for (int k = 0; k < points; k++) at.Add(new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle()));
                for (int k = 0; k < points; k++) normals.Add(new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle()));
                var triangles = new int[corners];
                for (int k = 0; k < corners; k++) triangles[k] = first + file.ReadInt32();
                parts.Add(triangles);
            }
            var mesh = new Mesh { name = name, indexFormat = at.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(at);
            mesh.SetNormals(normals);
            mesh.subMeshCount = parts.Count;
            for (int m = 0; m < parts.Count; m++) mesh.SetTriangles(parts[m], m);
            mesh.Optimize();
            string path = $"{Generated}/Car{name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            result[name] = (mesh, materials);
        }
        return result;
    }

    static Material CarMaterial(string name)
    {
        Material Lit(Color c, float smooth, float metal = 0f)
        {
            Material m = Paint("Car" + name, c, smooth);
            m.SetFloat("_Metallic", metal);
            return m;
        }
        Material Glow(Material m, Color light)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", light);
            return m;
        }
        switch (name)
        {
            case "Paint":                                      // metal flakes under clear lacquer
                Material paint = Lit(new Color(0.50f, 0.012f, 0.022f), 0.62f, 0.55f);
                paint.shader = Shader.Find("Universal Render Pipeline/Complex Lit");
                paint.SetFloat("_ClearCoat", 1f);
                paint.SetFloat("_ClearCoatMask", 1f);
                paint.SetFloat("_ClearCoatSmoothness", 0.96f);
                paint.EnableKeyword("_CLEARCOAT");
                return paint;
            case "Glass": return Lit(new Color(0.012f, 0.015f, 0.017f), 0.97f);
            case "LampGlass": return Lit(new Color(0.055f, 0.06f, 0.065f), 0.95f, 0.3f);
            case "TailGlass": return Lit(new Color(0.16f, 0.004f, 0.006f), 0.94f);
            case "Gloss": return Lit(new Color(0.012f, 0.012f, 0.013f), 0.88f);
            case "Black": return Lit(new Color(0.018f, 0.018f, 0.019f), 0.25f);
            case "Gap": return Lit(new Color(0.004f, 0.004f, 0.004f), 0f);
            case "Chrome": return Lit(new Color(0.78f, 0.79f, 0.80f), 0.90f, 1f);
            case "Mirror": return Lit(new Color(0.85f, 0.87f, 0.9f), 0.98f, 1f);
            case "Lens": return Glow(Lit(new Color(0.7f, 0.75f, 0.8f), 0.97f, 0.6f), new Color(0.5f, 0.55f, 0.65f));
            case "DayLight": return Glow(Lit(Color.white, 0.8f), new Color(3.2f, 3.5f, 4f));
            case "BrakeLight": return Glow(Lit(new Color(0.5f, 0.01f, 0.01f), 0.8f), new Color(0.9f, 0.02f, 0.02f));
            case "Plate": return Lit(new Color(0.82f, 0.82f, 0.80f), 0.5f);
            case "Rubber": return Lit(new Color(0.022f, 0.022f, 0.023f), 0.22f);
            case "Rim": return Lit(new Color(0.20f, 0.205f, 0.215f), 0.78f, 0.9f);
            case "Disc": return Lit(new Color(0.42f, 0.42f, 0.43f), 0.68f, 1f);
            case "Caliper": return Lit(new Color(0.60f, 0.35f, 0.03f), 0.72f);     // gold: ceramic brakes
            default: throw new System.ArgumentException("No material for car part " + name);
        }
    }

    static GameObject CarPart(string name, Transform parent, (Mesh mesh, string[] materials) part)
    {
        var o = new GameObject(name);
        o.transform.SetParent(parent, false);
        o.AddComponent<MeshFilter>().sharedMesh = part.mesh;
        o.AddComponent<MeshRenderer>().sharedMaterials = System.Array.ConvertAll(part.materials, CarMaterial);
        return o;
    }
}
