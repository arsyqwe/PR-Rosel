using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shadows cost a draw per object and cascade. Here everything that stands still in the crowded squares of ground, the town, gets one plain
/// mesh per square for its shadow; the detailed objects there throw none themselves.</summary>
public static partial class DriveDemoScene
{
    const float ShadowSquare = 160f;
    const int Crowded = 12;                                       // objects with a shadow in a square

    // Parts whose shadow nobody misses: they lie on a wall, in a window or under a car
    static readonly string[] shadowless = { "House frames", "House iron", "House glass", "House curtains", "House doors", "House panels", "Garden plinth", "Garden iron", "Parked tyres", "Parked windows", "pvc ", "chrome ", "rubber ", "paint " };

    /// <summary>Grid on which corners are joined, and how far the shape lies below the real one (m); 0: every corner stays.</summary>
    static (float grid, float sink) Coarse(string name, bool model) =>
        name.Contains("tile") && model ? (0.40f, 0.06f) : name.StartsWith("Parked") || name.StartsWith("carpaint") ? (0.18f, 0.03f) : model ? (0.24f, 0f) : (0f, 0f);

    sealed class ShadowShape
    {
        public readonly List<Vector3> At = new List<Vector3>(), Normal = new List<Vector3>();
        public readonly List<int> Triangles = new List<int>();
        public readonly Dictionary<Vector3Int, int> Joined = new Dictionary<Vector3Int, int>();
    }

    static void PlainShadows(Transform root)
    {
        Transform old = root.Find("Shadows");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        string folder = D100Generated + "/Shadows";
        AssetDatabase.DeleteAsset(folder);
        AssetDatabase.CreateFolder(D100Generated, "Shadows");
        var shapes = new Dictionary<Vector2Int, ShadowShape>();
        int casters = 0;
        static Vector2Int Square(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / ShadowSquare), Mathf.FloorToInt(p.z / ShadowSquare));
        var all = new List<MeshRenderer>();
        long before = 0, after = 0;
        foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).OrderBy(r => r.name, System.StringComparer.Ordinal))
        {
            Mesh mesh = r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
            if (mesh == null || !r.enabled || !r.gameObject.isStatic || r.shadowCastingMode != ShadowCastingMode.On) continue;
            if (r.sharedMaterials.Any(m => m == null || m.shader.name == "Rosel/Foliage" || m.IsKeywordEnabled("_ALPHATEST_ON"))) continue;       // the shape is in the picture
            all.Add(r);
        }
        var busy = all.GroupBy(r => Square(r.bounds.center)).Where(g => g.Count() >= Crowded).Select(g => g.Key).ToHashSet();
        var share = new Dictionary<string, int>();
        foreach (MeshRenderer r in all)
        {
            if (!busy.Contains(Square(r.bounds.center))) continue;
            Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
            r.shadowCastingMode = ShadowCastingMode.Off;
            casters++;
            if (shadowless.Any(s => r.name.StartsWith(s))) continue;
            var (grid, sink) = Coarse(r.name, r.transform.root.name.StartsWith("Modelled"));
            Matrix4x4 place = r.transform.localToWorldMatrix;
            Vector3[] at = mesh.vertices, normals = mesh.normals;
            for (int k = 0; k < at.Length; k++) at[k] = place.MultiplyPoint3x4(at[k]) - Vector3.up * sink;
            int[] t = mesh.triangles;
            before += t.Length / 3;
            // Large faces first: they keep their corners, small ones give way
            var order = Enumerable.Range(0, t.Length / 3).ToArray();
            if (grid > 0f)
            {
                var size = order.Select(k => -Vector3.Cross(at[t[3 * k + 1]] - at[t[3 * k]], at[t[3 * k + 2]] - at[t[3 * k]]).sqrMagnitude).ToArray();
                System.Array.Sort(size, order);
            }
            var touched = new HashSet<ShadowShape>();
            var exact = new Dictionary<(Vector2Int, int), int>();
            bool ledges = r.name.StartsWith("House plinth");                   // roofs over doors count, window sills do not
            foreach (int k in order)
            {
                if (ledges && Mathf.Max((at[t[3 * k]] - at[t[3 * k + 1]]).sqrMagnitude, (at[t[3 * k + 1]] - at[t[3 * k + 2]]).sqrMagnitude, (at[t[3 * k + 2]] - at[t[3 * k]]).sqrMagnitude) < 1.7f * 1.7f) continue;
                Vector3 middle = (at[t[3 * k]] + at[t[3 * k + 1]] + at[t[3 * k + 2]]) / 3f;
                Vector2Int key = Square(middle);
                if (!shapes.TryGetValue(key, out ShadowShape shape)) shapes[key] = shape = new ShadowShape();
                if (touched.Add(shape)) shape.Joined.Clear();
                int Corner(int v)
                {
                    int found;
                    if (grid > 0f)
                    {
                        Vector3Int cell = Vector3Int.FloorToInt(at[v] / grid);
                        if (shape.Joined.TryGetValue(cell, out found)) return found;
                        shape.Joined[cell] = shape.At.Count;
                    }
                    else
                    {
                        if (exact.TryGetValue((key, v), out found)) return found;
                        exact[(key, v)] = shape.At.Count;
                    }
                    shape.At.Add(at[v]);
                    shape.Normal.Add(normals.Length > v ? place.MultiplyVector(normals[v]).normalized : Vector3.up);
                    return shape.At.Count - 1;
                }
                int a = Corner(t[3 * k]), b = Corner(t[3 * k + 1]), c = Corner(t[3 * k + 2]);
                if (a == b || b == c || c == a) continue;
                string kind = r.name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' ', '-');
                share[kind] = share.GetValueOrDefault(kind) + 1;
                shape.Triangles.Add(a);
                shape.Triangles.Add(b);
                shape.Triangles.Add(c);
            }
        }
        var parent = new GameObject("Shadows").transform;
        parent.SetParent(root, false);
        Material plain = Fresh("ShadowOnly", "Rosel/ShadowOnly");
        foreach (var (key, s) in shapes)
        {
            if (s.Triangles.Count == 0) continue;
            // 12 bytes per corner: the place as a share of the box around the shape (a few mm), the normal as it is in the world
            Vector3 low = s.At.Aggregate(Vector3.Min), size = s.At.Aggregate(Vector3.Max) - low + Vector3.one * 0.01f;
            var corners = new ushort[6 * s.At.Count];
            for (int k = 0; k < s.At.Count; k++)
            {
                Vector3 p = s.At[k] - low, n = s.Normal[k];
                for (int d = 0; d < 3; d++) corners[6 * k + d] = (ushort)Mathf.RoundToInt(65535f * p[d] / size[d]);
                corners[6 * k + 4] = (ushort)((byte)(sbyte)Mathf.RoundToInt(127f * n.x) | (byte)(sbyte)Mathf.RoundToInt(127f * n.y) << 8);
                corners[6 * k + 5] = (byte)(sbyte)Mathf.RoundToInt(127f * n.z);
            }
            var mesh = new Mesh { name = $"Shadow {key.x} {key.y}", indexFormat = s.At.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertexBufferParams(s.At.Count, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.UNorm16, 4), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4));
            mesh.SetVertexBufferData(corners, 0, 0, corners.Length);
            mesh.SetTriangles(s.Triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.one / 2f, Vector3.one);
            AssetDatabase.CreateAsset(mesh, $"{folder}/{mesh.name}.asset");
            var o = new GameObject(mesh.name);
            o.transform.SetParent(parent, false);
            o.transform.position = low;
            o.transform.localScale = size;
            o.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = o.AddComponent<MeshRenderer>();
            r.sharedMaterial = plain;
            r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            r.lightProbeUsage = LightProbeUsage.Off;
            GameObjectUtility.SetStaticEditorFlags(o, (StaticEditorFlags)~0 & ~StaticEditorFlags.BatchingStatic);      // Unity cannot join corners stored this small
            after += s.Triangles.Count / 3;
        }
        Debug.Log($"Shadows: {casters} objects, {before / 1000} k triangles -> {parent.childCount} shapes, {after / 1000} k triangles: " + string.Join(", ", share.OrderByDescending(k => k.Value).Take(12).Select(k => $"{k.Key} {k.Value / 1000}")));
    }
}
