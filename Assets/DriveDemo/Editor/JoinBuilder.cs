using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>One scene out of the two pieces of the D-100: everything west of a line comes from the first, everything east of it from the second.
/// Both pieces are made from the same data, so they meet within a centimetre there.</summary>
public static partial class DriveDemoScene
{
    public const string WholePath = "Assets/Whole/Whole.unity";
    const string WholeMade = "Assets/Whole/Generated";
    const float Seam = 2600f;                                      // on a grid line of both far terrains, no house within 15 m

    [MenuItem("Rosel/Join Yeniçağa and Gerede")]
    public static void Join()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        AssetDatabase.DeleteAsset(WholeMade);
        Directory.CreateDirectory(WholeMade);
        AssetDatabase.Refresh();
        var scene = EditorSceneManager.OpenScene(D100Path, OpenSceneMode.Single);
        HillRoad west = Object.FindFirstObjectByType<HillRoad>();
        var other = EditorSceneManager.OpenScene(GeredePath, OpenSceneMode.Additive);
        HillRoad east = other.GetRootGameObjects().Select(o => o.GetComponent<HillRoad>()).First(r => r != null);
        Vector4 Start(HillRoad road)
        {
            Transform t = road.gameObject.scene.GetRootGameObjects().Select(o => o.GetComponent<VehicleBridge>()).First(b => b != null).transform;
            return new Vector4(t.position.x, t.position.y, t.position.z, t.eulerAngles.y);
        }
        Vector4 first = Start(west);
        EditorSceneManager.MoveGameObjectToScene(east.gameObject, scene);
        EditorSceneManager.CloseScene(other, true);
        west.name = "D-100 Yenicaga";
        east.name = "D-100 Gerede";

        int cut = 0, gone = 0;
        foreach (HillRoad road in new[] { west, east })
        {
            bool left = road == west;
            foreach (MeshRenderer r in road.GetComponentsInChildren<MeshRenderer>(true))
            {
                Bounds b = r.bounds;
                if (left ? b.max.x <= Seam : b.min.x >= Seam) continue;
                if (left ? b.min.x >= Seam : b.max.x <= Seam) { Object.DestroyImmediate(r.gameObject); gone++; continue; }
                var filter = r.GetComponent<MeshFilter>();
                bool shadow = r.transform.parent != null && r.transform.parent.name == "Shadows";
                Mesh mesh = shadow ? Sorted(filter.sharedMesh, r.transform.localToWorldMatrix, left) : Clipped(filter.sharedMesh, r.transform.localToWorldMatrix, left);
                AssetDatabase.CreateAsset(mesh, $"{WholeMade}/{(left ? "West" : "East")} {cut++} {string.Concat(r.name.Split(Path.GetInvalidFileNameChars()))}.asset");
                filter.sharedMesh = mesh;
            }
            foreach (Terrain t in road.GetComponentsInChildren<Terrain>(true))
            {
                float from = t.transform.position.x, until = from + t.terrainData.size.x;
                if (left ? until <= Seam : from >= Seam) continue;
                if (left ? from >= Seam : until <= Seam) { Object.DestroyImmediate(t.gameObject); gone++; continue; }
                var m = new Material(t.materialTemplate);
                m.EnableKeyword("_CUT");
                m.SetVector("_Cut", left ? new Vector4(-1e6f, Seam) : new Vector4(Seam, 1e6f));
                AssetDatabase.CreateAsset(m, $"{WholeMade}/{(left ? "West" : "East")} land.mat");
                t.materialTemplate = m;
            }
            Trim(road.GetComponent<TreeField>(), "data", 6, left);
            Trim(road.GetComponent<MeadowGrass>(), "reeds", 5, left);
            TrimMeadow(road.GetComponent<MeadowGrass>(), left);
            int at = StationAt(road, Seam);
            Put(road.GetComponent<RoadsideGrass>(), left ? "last" : "first", p => p.intValue = at);
        }
        Curtain(west, east);

        // One night and one mirror for both
        Night night = west.GetComponent<Night>(), second_ = east.GetComponent<Night>();
        TextAsset a = Trim(night, "lamps", 4, true), c = Trim(second_, "lamps", 4, false);
        Renderer[] windows = Renderers(night, "windows").Concat(Renderers(second_, "windows")).ToArray();
        Set(night, ("lamps", Kept("Lamps", a.bytes.Concat(c.bytes).ToArray())), ("windows", windows));
        Object.DestroyImmediate(second_);
        LakeMirror mirror = west.GetComponent<LakeMirror>(), double_ = east.GetComponent<LakeMirror>();
        Set(mirror, ("lakes", Renderers(mirror, "lakes").Concat(Renderers(double_, "lakes")).ToArray()));
        Object.DestroyImmediate(double_);

        var car = Object.FindFirstObjectByType<VehicleBridge>();
        var joined = new GameObject("D-100").AddComponent<JoinedRoad>();
        MeshRenderer[] small = new[] { west, east }.SelectMany(r => r.GetComponentsInChildren<MeshRenderer>())
            .Where(r => r.gameObject.isStatic && r.bounds.size.magnitude < 2500f).ToArray();                 // larger ones are land
        Set(joined.gameObject.AddComponent<FarThings>(), ("things", small));
        Set(joined, ("west", west), ("east", east), ("car", car));
        Put(joined, "seam", p => p.floatValue = Seam);
        int town = StationAt(east, 6860f);                         // just before Gerede
        Vector2 way = east.Ahead(town);
        Vector3 there = east.Beside(town, east.HalfGap(town) + HillRoad.Lane / 2f);
        var starts = new[] { first, new Vector4(there.x, there.y, there.z, Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg) };
        Put(joined, "starts", p => { p.arraySize = starts.Length; for (int k = 0; k < starts.Length; k++) p.GetArrayElementAtIndex(k).vector4Value = starts[k]; });
        Put(joined, "names", p => { p.arraySize = 2; p.GetArrayElementAtIndex(0).stringValue = "Yeniçağa"; p.GetArrayElementAtIndex(1).stringValue = "Gerede girişi"; });
        Set(car, ("track", joined));
        Renew();
        EditorSceneManager.SaveScene(scene, WholePath);
        AssetDatabase.SaveAssets();
        Debug.Log($"Joined: {cut} meshes cut, {gone} left out, {small.Length} things to leave out when far, {windows.Length} groups of windows, {(a.bytes.Length + c.bytes.Length) / 16} lamps");
    }

    static void Put(Object target, string field, System.Action<SerializedProperty> set)
    {
        var so = new SerializedObject(target);
        set(so.FindProperty(field));
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static IEnumerable<Renderer> Renderers(Object of, string field)
    {
        SerializedProperty p = new SerializedObject(of).FindProperty(field);
        return Enumerable.Range(0, p.arraySize).Select(k => p.GetArrayElementAtIndex(k).objectReferenceValue as Renderer).Where(r => r != null).ToArray();
    }

    static TextAsset Kept(string name, byte[] bytes)
    {
        string path = $"{WholeMade}/{name}.bytes";
        File.WriteAllBytes(path, bytes);
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
    }

    /// <summary>Of a list of things, each so many single precision numbers that begin with x, keeps those on one side of the cut.</summary>
    static TextAsset Trim(Object of, string field, int numbers, bool left)
    {
        byte[] all = ((TextAsset)new SerializedObject(of).FindProperty(field).objectReferenceValue).bytes;
        var kept = new List<byte>(all.Length);
        for (int k = 0; k + 4 * numbers <= all.Length; k += 4 * numbers)
            if (System.BitConverter.ToSingle(all, k) < Seam == left) kept.AddRange(new System.ArraySegment<byte>(all, k, 4 * numbers));
        TextAsset made = Kept($"{(left ? "West" : "East")} {field}", kept.ToArray());
        Set(of, (field, made));
        return made;
    }

    static void TrimMeadow(MeadowGrass meadow, bool left)
    {
        var so = new SerializedObject(meadow);
        byte[] map = ((TextAsset)so.FindProperty("cells").objectReferenceValue).bytes;
        int columns = so.FindProperty("columns").intValue;
        float from = so.FindProperty("from").vector2Value.x;
        for (int k = 0; k < map.Length; k++)
            if (from + (k % columns + 0.5f) * MeadowGrass.Cell < Seam != left) map[k] = 0;
        Set(meadow, ("cells", Kept((left ? "West" : "East") + " meadow", map)));
    }

    /// <summary>The part of a mesh on one side of the cut, with new corners on the cut itself.</summary>
    static Mesh Clipped(Mesh mesh, Matrix4x4 place, bool left)
    {
        Vector3[] at = mesh.vertices, normals = mesh.normals;
        Vector4[] tangents = mesh.tangents;
        Color[] colours = mesh.colors;
        var uv = new List<Vector4>[4];
        for (int k = 0; k < 4; k++) mesh.GetUVs(k, uv[k] = new List<Vector4>());
        var newAt = new List<Vector3>();
        var newNormals = new List<Vector3>();
        var newTangents = new List<Vector4>();
        var newColours = new List<Color>();
        var newUv = new[] { new List<Vector4>(), new List<Vector4>(), new List<Vector4>(), new List<Vector4>() };
        float Inside(int v) { float x = place.MultiplyPoint3x4(at[v]).x - Seam; return left ? 0.03f - x : x; }      // 3 cm over each other, so that no light shows between them
        var known = new Dictionary<(int, int), int>();
        int Corner(int a, int b, float t)                          // t of the way from corner a to b
        {
            if (known.TryGetValue((a, b), out int k)) return k;
            known[(a, b)] = k = newAt.Count;
            newAt.Add(Vector3.Lerp(at[a], at[b], t));
            if (normals.Length > 0) newNormals.Add(Vector3.Lerp(normals[a], normals[b], t).normalized);
            if (tangents.Length > 0) { Vector4 q = Vector4.Lerp(tangents[a], tangents[b], t); q.w = tangents[a].w; newTangents.Add(q); }
            if (colours.Length > 0) newColours.Add(Color.Lerp(colours[a], colours[b], t));
            for (int n = 0; n < 4; n++) if (uv[n].Count > 0) newUv[n].Add(Vector4.Lerp(uv[n][a], uv[n][b], t));
            return k;
        }
        var parts = new List<int>[mesh.subMeshCount];
        for (int s = 0; s < parts.Length; s++)
        {
            parts[s] = new List<int>();
            int[] t = mesh.GetTriangles(s);
            for (int k = 0; k < t.Length; k += 3)
            {
                var ring = new List<int>(4);
                for (int e = 0; e < 3; e++)
                {
                    int a = t[k + e], b = t[k + (e + 1) % 3];
                    float p = Inside(a), q = Inside(b);
                    if (p >= 0f) ring.Add(Corner(a, a, 0f));
                    if (p >= 0f != q >= 0f) ring.Add(a < b ? Corner(a, b, p / (p - q)) : Corner(b, a, q / (q - p)));
                }
                for (int e = 2; e < ring.Count; e++) { parts[s].Add(ring[0]); parts[s].Add(ring[e - 1]); parts[s].Add(ring[e]); }
            }
        }
        var made = new Mesh { name = mesh.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        made.SetVertices(newAt);
        if (newNormals.Count > 0) made.SetNormals(newNormals);
        if (newTangents.Count > 0) made.SetTangents(newTangents);
        if (newColours.Count > 0) made.SetColors(newColours);
        for (int n = 0; n < 4; n++) if (newUv[n].Count > 0) made.SetUVs(n, newUv[n]);
        made.subMeshCount = parts.Length;
        for (int s = 0; s < parts.Length; s++) made.SetTriangles(parts[s], s);
        made.RecalculateBounds();
        return made;
    }

    /// <summary>Shadow shapes are stored in small numbers: their corners stay, only triangles on the other side go.</summary>
    static Mesh Sorted(Mesh mesh, Matrix4x4 place, bool left)
    {
        Mesh made = Object.Instantiate(mesh);
        made.name = mesh.name;
        Vector3[] at = mesh.vertices;
        int[] t = mesh.triangles;
        var kept = new List<int>(t.Length);
        for (int k = 0; k < t.Length; k += 3)
            if (place.MultiplyPoint3x4((at[t[k]] + at[t[k + 1]] + at[t[k + 2]]) / 3f).x < Seam == left) kept.AddRange(new[] { t[k], t[k + 1], t[k + 2] });
        made.SetTriangles(kept, 0, false);
        return made;
    }

    /// <summary>A wall just below the ground along the cut: where a detailed terrain meets a coarser one, no gap shows the sky.</summary>
    static void Curtain(HillRoad west, HillRoad east)
    {
        var at = new List<Vector3>();
        var triangles = new List<int>();
        Vector3 Top(float z)
        {
            HillRoad road = z < 1750f ? west : east;
            road.Locate(Seam, z, out int i, out _, out double d);
            bool paved = System.Math.Abs(d) < road.HalfGap(i) + 9f || road.ToSideRoad(Seam, z, out _) < 3.0;
            return new Vector3(Seam, (float)road.Height(Seam, z) - (paved ? 0.6f : 0.08f), z);
        }
        for (float z = -2100f; z < 3600f; z += 5f)
        {
            Vector3 p = Top(z), q = Top(z + 5f), down = Vector3.down * 30f;
            Quad((at, triangles), p + down, q + down, p, q);
            Quad((at, triangles), q + down, p + down, q, p);
        }
        string before = D100Generated;
        D100Generated = WholeMade;
        try { SaveMesh("Curtain", west.transform, AssetDatabase.LoadAssetAtPath<Material>("Assets/D100/Generated/Land.mat"), at.ToArray(), null, triangles, false); }
        finally { D100Generated = before; }
    }
}
