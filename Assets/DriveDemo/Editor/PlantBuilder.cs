using System.Collections.Generic;
using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Modelled trees, grass and stones from Art/Plants.bytes and Art/Grass.bytes (made by Tools/art/build_plants.py from CC0 models).</summary>
public static partial class DriveDemoScene
{
    const float CardShape = 584f / 832f;             // width by height of one field in Trees.png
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

    /// <summary>Draws Art/Trees.png again from the modelled plants of the built scene, so that a tree keeps its shape and colour when the picture on a card takes over far away.</summary>
    [MenuItem("Rosel/Draw tree pictures")]
    public static void DrawTreePictures()
    {
        const int cell = 584, tall = 832, fine = 4;
        using var file = new BinaryReader(File.OpenRead(Art + "/Plants.bytes"));
        int kinds = file.ReadInt32();
        var all = new Color[kinds * cell * tall];
        var target = new RenderTexture(cell * fine, tall * fine, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var copy = new Texture2D(cell * fine, tall * fine, TextureFormat.RGBA32, false);
        var paint = new Material(Shader.Find("Hidden/Rosel/PlantPicture"));
        for (int k = 0; k < kinds; k++)
        {
            float high = Kinds[k].high;                               // the plant fills this part of the height; 1 m of the model
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{D100Generated}/Plant {k}.asset");
            var leaves = AssetDatabase.LoadAssetAtPath<Material>($"{D100Generated}/Leaves{k}.mat");
            var bark = AssetDatabase.LoadAssetAtPath<Material>($"{D100Generated}/Bark{(k < 3 ? 0 : k == 6 ? 3 : k)}.mat");
            Debug.Log($"Plant {k}: reaches {Mathf.Max(-mesh.bounds.min.x, mesh.bounds.max.x) / (0.5f * CardShape / high):0.00} of half its field, height {mesh.bounds.max.y:0.00}");
            RenderTexture.active = target;
            GL.Clear(true, true, Color.clear);
            GL.PushMatrix();
            float half = 0.5f * CardShape / high;
            GL.LoadProjectionMatrix(Matrix4x4.Ortho(-half, half, 0f, 1f / high, -5f, 5f));
            GL.modelview = Matrix4x4.Scale(new Vector3(1f, 1f, -1f));
            for (int part = 0; part < 2; part++)
            {
                Material from = part == 0 ? leaves : bark;
                paint.SetTexture("_BaseMap", from.mainTexture);
                paint.SetFloat("_Cutoff", part == 0 ? from.GetFloat("_Cutoff") : 0f);
                Color tint = part == 0 ? Color.white : new Color(from.color.r / LeafTint.r, from.color.g / LeafTint.g, from.color.b / LeafTint.b);     // the card is tinted like a leaf
                paint.SetColor("_Tint", tint);
                paint.SetPass(0);
                Graphics.DrawMeshNow(mesh, Matrix4x4.identity, part);
            }
            GL.PopMatrix();
            copy.ReadPixels(new Rect(0, 0, cell * fine, tall * fine), 0, 0);
            Color[] px = copy.GetPixels();
            for (int y = 0; y < tall; y++)
                for (int x = 0; x < cell; x++)
                {
                    Vector4 sum = default;
                    for (int q = 0; q < fine * fine; q++)
                    {
                        Color c = px[(y * fine + q / fine) * cell * fine + x * fine + q % fine];
                        if (c.a > 0.5f) sum += new Vector4(c.r, c.g, c.b, 1f);
                    }
                    if (sum.w > 0f) all[y * kinds * cell + k * cell + x] = new Color(sum.x / sum.w, sum.y / sum.w, sum.z / sum.w, sum.w / (fine * fine));
                }
        }
        RenderTexture.active = null;
        // Clear places take the colour of the plant around them, or its edge would turn black in the distance
        int wide = kinds * cell;
        var levels = new List<(Vector4[] px, int w, int h)> { (System.Array.ConvertAll(all, c => new Vector4(c.r * c.a, c.g * c.a, c.b * c.a, c.a)), wide, tall) };
        while (levels[levels.Count - 1].h > 8)
        {
            var (from, w, h) = levels[levels.Count - 1];
            var half = new Vector4[w / 2 * (h / 2)];
            for (int y = 0; y < h / 2; y++) for (int x = 0; x < w / 2; x++) half[y * (w / 2) + x] = from[2 * y * w + 2 * x] + from[2 * y * w + 2 * x + 1] + from[(2 * y + 1) * w + 2 * x] + from[(2 * y + 1) * w + 2 * x + 1];
            levels.Add((half, w / 2, h / 2));
        }
        for (int y = 0; y < tall; y++)
            for (int x = 0; x < wide; x++)
            {
                Color c = all[y * wide + x];
                if (c.a > 0f) continue;
                for (int l = 1; l < levels.Count; l++)
                {
                    Vector4 v = levels[l].px[Mathf.Min(y >> l, levels[l].h - 1) * levels[l].w + Mathf.Min(x >> l, levels[l].w - 1)];
                    if (v.w > 0.01f) { all[y * wide + x] = new Color(v.x / v.w, v.y / v.w, v.z / v.w, 0f); break; }
                }
            }
        var result = new Texture2D(wide, tall, TextureFormat.RGBA32, false);
        result.SetPixels(all);
        File.WriteAllBytes(Art + "/Trees.png", result.EncodeToPNG());
        var importer = (TextureImporter)AssetImporter.GetAtPath(Art + "/Trees.png");
        importer.mipMapsPreserveCoverage = true;                      // or crowns grow thin and vanish with the distance
        importer.alphaTestReferenceValue = 0.4f;
        importer.maxTextureSize = 4096;
        importer.SaveAndReimport();
        AssetDatabase.ImportAsset(Art + "/Trees.png");
    }

    /// <summary>Pictures of trees on cards; the crown is darkened as much as the leaves of a model shade each other.</summary>
    static Material Crowns(string name)
    {
        Material m = Leafy(D100Generated, name, "Trees.png", LeafTint, 0.006f, 0.5f, 0f);
        m.SetFloat("_Crown", 1f);
        return m;
    }

    static Material Modelled(string name, string picture, Color tint, float sway, float through)
    {
        Material m = Leafy(D100Generated, name, picture, tint, sway, through, 0f);
        m.SetFloat("_Baked", 2f);
        return m;
    }

    static void PlantTrees(Transform root, List<float> list)
    {
        var road = root.GetComponent<HillRoad>();
        var clear = new List<float>();                                // no crown hangs over a street that can be driven
        for (int k = 0; k + 5 < list.Count; k += 6)
            if (road == null || road.ToSideRoad(list[k], list[k + 2], out _, true) > 1.2f + 0.38f * list[k + 3]) clear.AddRange(list.GetRange(k, 6));
        list = clear;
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
            cards[k] = Cards($"{D100Generated}/Plant card {k}.asset", 2, CardShape * wide / high, 1f, middle - half, middle + half, high);
            leaves[k] = Modelled("Leaves" + k, $"Leaves{k}.png", LeafTint, 0.012f, 0.6f);
            int bark = k < 3 ? 0 : k == 6 ? 3 : k;
            Material m = wood[k] = PaintIn(D100Generated, "Bark" + bark, new Color(0.85f, 0.85f, 0.85f), 0.05f);
            m.mainTexture = Picture($"Bark{bark}.jpg");
            m.enableInstancing = true;
        }
        Debug.Log($"Trees near the road: {list.Count / 6}");
        Set(root.gameObject.AddComponent<TreeField>(), ("data", AssetDatabase.LoadAssetAtPath<TextAsset>(path)), ("models", models), ("leaves", leaves), ("wood", wood),
            ("cards", cards), ("picture", Crowns("TreePictures")));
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
            m.SetFloat("_Dry", 0.2f);
            m.SetColor("_LandMean", new Color(0.42f, 0.47f, 0.25f));
        }
        Set(root.gameObject.AddComponent<RoadsideGrass>(), ("road", road), ("tuft", Cards(D100Generated + "/Tuft.asset", 3, 1f, 1f, 0f, 1f, 1f)),
            ("material", cards), ("patches", patches),
            ("blades", blades), ("stones", stones), ("stone", stone));
    }
}
