using System.Collections.Generic;
using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Modelled trees, grass and stones from Art/Plants.bytes and Art/Grass.bytes (made by Tools/art/build_plants.py from CC0 models).</summary>
public static partial class DriveDemoScene
{
    static readonly Color LeafTint = new Color(0.72f, 0.80f, 0.70f);

    /// <summary>One plant or stone: positions, normals, picture coordinates, shade and height; parts become submeshes.</summary>
    static Mesh ReadPlant(BinaryReader file, string name, int parts, Vector3 scale)
    {
        List<Vector3> at = new List<Vector3>(), up = new List<Vector3>();
        List<Vector2> uv = new List<Vector2>(), shade = new List<Vector2>();
        var triangles = new List<int[]>();
        for (int part = 0; part < parts; part++)
        {
            int n = file.ReadInt32(), corners = file.ReadInt32(), first = at.Count;
            for (int i = 0; i < n; i++) at.Add(Vector3.Scale(new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle()), scale));
            for (int i = 0; i < n; i++) up.Add(new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle()));
            for (int i = 0; i < n; i++) uv.Add(new Vector2(file.ReadSingle(), file.ReadSingle()));
            for (int i = 0; i < n; i++) shade.Add(new Vector2(file.ReadSingle(), file.ReadSingle() * scale.y));
            var t = new int[corners];
            for (int i = 0; i < corners; i++) t[i] = first + file.ReadInt32();
            triangles.Add(t);
        }
        var mesh = new Mesh { name = name, indexFormat = at.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(at);
        mesh.SetNormals(up);
        mesh.SetUVs(0, uv);
        mesh.SetUVs(1, shade);
        mesh.subMeshCount = parts;
        for (int part = 0; part < parts; part++) mesh.SetTriangles(triangles[part], part);
        mesh.RecalculateBounds();
        string path = $"{D100Generated}/{name}.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    static Material Modelled(string name, string picture, Color tint, float sway, float through)
    {
        Material m = Leafy(D100Generated, name, picture, tint, sway, through, 0f);
        m.SetFloat("_Baked", 2f);
        return m;
    }

    static void PlantTrees(Transform root, List<float> list)
    {
        string path = D100Generated + "/NearTrees.bytes";
        var bytes = new byte[4 * list.Count];
        System.Buffer.BlockCopy(list.ToArray(), 0, bytes, 0, bytes.Length);
        File.WriteAllBytes(path, bytes);
        AssetDatabase.ImportAsset(path);

        using var file = new BinaryReader(File.OpenRead(Art + "/Plants.bytes"));
        int kinds = file.ReadInt32();
        Mesh[] models = new Mesh[kinds], cards = new Mesh[kinds];
        Material[] leaves = new Material[kinds], wood = new Material[kinds];
        for (int k = 0; k < kinds; k++)
        {
            float wide = file.ReadSingle(), high = file.ReadSingle(), middle = (k + 0.5f) / kinds, half = 0.5f * wide / kinds;
            models[k] = ReadPlant(file, "Plant " + k, 2, Vector3.one);
            cards[k] = Cards($"{D100Generated}/Plant card {k}.asset", 2, 0.5f * wide / high, 1f, middle - half, middle + half, high);
            leaves[k] = Modelled("Leaves" + k, $"Leaves{k}.png", LeafTint, 0.012f, 0.6f);
            int bark = k < 3 ? 0 : k == 6 ? 3 : k;
            Material m = wood[k] = PaintIn(D100Generated, "Bark" + bark, new Color(0.85f, 0.85f, 0.85f), 0.05f);
            m.mainTexture = Picture($"Bark{bark}.jpg");
            m.enableInstancing = true;
        }
        Debug.Log($"Trees near the road: {list.Count / 6}");
        Set(root.gameObject.AddComponent<TreeField>(), ("data", AssetDatabase.LoadAssetAtPath<TextAsset>(path)), ("models", models), ("leaves", leaves), ("wood", wood),
            ("cards", cards), ("picture", Leafy(D100Generated, "TreePictures", "Trees.png", LeafTint, 0.006f, 0.5f, 0f)));
    }

    static void Lawn(Transform root, HillRoad road)
    {
        using var file = new BinaryReader(File.OpenRead(Art + "/Grass.bytes"));
        var patches = new Mesh[file.ReadInt32()];
        for (int k = 0; k < patches.Length; k++) patches[k] = ReadPlant(file, "Grass patch " + k, 1, new Vector3(1.9f, 2.7f, 1.9f));     // into a box of 1 m
        file.ReadSingle();
        var stones = new Mesh[file.ReadInt32()];
        for (int k = 0; k < stones.Length; k++) stones[k] = ReadPlant(file, "Stone " + k, 1, Vector3.one);
        Material stone = PaintIn(D100Generated, "Stones", new Color(0.95f, 0.93f, 0.90f), 0.08f);
        stone.mainTexture = Picture("Stones.jpg");
        stone.enableInstancing = true;
        var tint = new Color(1.05f, 1.15f, 0.85f);
        Material blades = Modelled("Blades", "Blades.png", tint, 0.05f, 0.7f), cards = Leafy(D100Generated, "GrassFar", "Grass.png", new Color(0.95f, 1.05f, 0.75f), 0.05f, 0.6f, 150f);
        foreach (Material m in new[] { blades, cards })
        {
            m.SetTexture("_LandMap", Satellite("near.jpg", true));
            m.SetVector("_LandArea", new Vector4(Near.x, Near.y, Near.width, Near.height));
            m.SetFloat("_Dry", 0.36f);
            m.SetColor("_LandMean", new Color(0.42f, 0.47f, 0.25f));
        }
        Set(root.gameObject.AddComponent<RoadsideGrass>(), ("road", road), ("tuft", Cards(D100Generated + "/Tuft.asset", 3, 1f, 1f, 0f, 1f, 1f)),
            ("material", cards), ("patches", patches),
            ("blades", blades), ("stones", stones), ("stone", stone));
    }
}
