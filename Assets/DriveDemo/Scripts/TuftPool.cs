using System.Collections.Generic;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Tufts of grass that stay in the memory of the graphics card, one slot per patch of ground. Each frame only says which parts of which
    /// slots to draw, so that a hundred thousand tufts are one draw call and nothing is copied.</summary>
    public sealed class TuftPool<TKey>
    {
        const int Chunk = 40;                                  // tufts that are drawn together; the same number is in Foliage.shader

        static readonly int Tufts = Shader.PropertyToID("_Tufts"), Chunks = Shader.PropertyToID("_Chunks"), Cut = Shader.PropertyToID("_NearCut");
        readonly int perSlot, slots;
        readonly Dictionary<TKey, int> slotOf = new Dictionary<TKey, int>();
        readonly TKey[] owner;
        readonly int[] lastUse;
        readonly List<int> parts = new List<int>();
        readonly Matrix4x4[] padded;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        GraphicsBuffer all, list;
        int frame = 1;

        public TuftPool(int perSlot, int slots)
        {
            this.perSlot = (perSlot + Chunk - 1) / Chunk * Chunk;
            this.slots = slots;
            owner = new TKey[slots];
            lastUse = new int[slots];
            padded = new Matrix4x4[this.perSlot];
        }

        public void Release()
        {
            all?.Release();
            list?.Release();
            all = list = null;
            slotOf.Clear();
            System.Array.Clear(lastUse, 0, slots);
        }

        /// <summary>Draw some tufts of a patch this frame, rounded up to whole chunks.</summary>
        public void Add(TKey key, Matrix4x4[] tufts, int from, int some)
        {
            all ??= new GraphicsBuffer(GraphicsBuffer.Target.Structured, perSlot * slots, 64);
            if (!slotOf.TryGetValue(key, out int slot))
            {
                slot = 0;
                for (int k = 1; k < slots; k++) if (lastUse[k] < lastUse[slot]) slot = k;
                if (lastUse[slot] == frame) return;            // every slot is in this picture
                if (lastUse[slot] > 0) slotOf.Remove(owner[slot]);
                owner[slot] = key;
                slotOf[key] = slot;
                System.Array.Clear(padded, 0, perSlot);
                System.Array.Copy(tufts, padded, tufts.Length);
                all.SetData(padded, 0, slot * perSlot, perSlot);
            }
            lastUse[slot] = frame;
            for (int k = from / Chunk * Chunk; k < from + some; k += Chunk) parts.Add(slot * perSlot + k);
        }

        /// <summary>Draws what was added; tufts nearer to the eye than cut are left out.</summary>
        public void Draw(RenderParams how, Mesh tuft, Vector3 eye, float cut)
        {
            frame++;
            if (parts.Count == 0) return;
            if (list == null || list.count < parts.Count)
            {
                list?.Release();
                list = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.NextPowerOfTwo(parts.Count), 4);
            }
            list.SetData(parts);
            block.SetBuffer(Tufts, all);
            block.SetBuffer(Chunks, list);
            block.SetVector(Cut, new Vector4(eye.x, eye.z, cut * cut, 0f));
            how.matProps = block;
            Graphics.RenderMeshPrimitives(how, tuft, 0, parts.Count * Chunk);
            parts.Clear();
        }
    }
}
