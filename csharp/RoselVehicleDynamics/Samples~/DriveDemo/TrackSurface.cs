using System;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Tells the car model where the tarmac ends: a band along a closed centre line, grass elsewhere.
    /// The band is drawn once into a grid, because the model asks 16 times per millisecond.</summary>
    public sealed class TrackSurface : GroundSurface
    {
        const float Cell = 0.25f;   // m

        [Tooltip("World x, z of the centre line, a closed loop")]
        [SerializeField] Vector2[] centreLine = new Vector2[0];
        [Tooltip("Paved width to each side (m), kerbs included, one value per point")]
        [SerializeField] float[] halfWidth = new float[0];

        bool[] paved;
        int columns, rows;
        Vector2 origin;

        public void SetTrack(Vector2[] line, float[] widths)
        {
            if (line.Length != widths.Length) throw new ArgumentException("one width per point");
            centreLine = line;
            halfWidth = widths;
            paved = null;
        }

        /// <summary>Grip and extra rolling resistance of the ground at a world position.</summary>
        public override (double grip, double rolling) At(float x, float z)
        {
            if (paved == null) Draw();
            if (columns == 0) return (1.0, 0.0);   // no usable track: tarmac everywhere
            int c = Mathf.FloorToInt((x - origin.x) / Cell), r = Mathf.FloorToInt((z - origin.y) / Cell);
            return c >= 0 && r >= 0 && c < columns && r < rows && paved[r * columns + c] ? (1.0, 0.0) : RoadEnvironment.Grass;
        }

        void Draw()
        {
            paved = new bool[0];
            columns = rows = 0;
            if (centreLine.Length == 0 || centreLine.Length != halfWidth.Length)
            {
                Debug.LogError("TrackSurface needs a centre line and one half width per point; using tarmac everywhere", this);
                return;
            }
            Vector2 low = Vector2.positiveInfinity, high = Vector2.negativeInfinity;
            float widest = 0f;
            for (int i = 0; i < centreLine.Length; i++)
            {
                low = Vector2.Min(low, centreLine[i]);
                high = Vector2.Max(high, centreLine[i]);
                widest = Mathf.Max(widest, halfWidth[i]);
            }
            origin = low - Vector2.one * widest;
            columns = Mathf.CeilToInt((high.x + widest - origin.x) / Cell);
            rows = Mathf.CeilToInt((high.y + widest - origin.y) / Cell);
            paved = new bool[columns * rows];
            for (int i = 0; i < centreLine.Length; i++)
            {
                Vector2 a = centreLine[i], b = centreLine[(i + 1) % centreLine.Length], along = b - a;
                float w = halfWidth[i], length = Mathf.Max(along.sqrMagnitude, 1e-6f);
                Vector2 from = (Vector2.Min(a, b) - Vector2.one * w - origin) / Cell, to = (Vector2.Max(a, b) + Vector2.one * w - origin) / Cell;
                for (int r = Mathf.Max(0, (int)from.y); r <= Mathf.Min(rows - 1, (int)to.y); r++)
                    for (int c = Mathf.Max(0, (int)from.x); c <= Mathf.Min(columns - 1, (int)to.x); c++)
                    {
                        Vector2 p = origin + new Vector2(c + 0.5f, r + 0.5f) * Cell;
                        Vector2 near = a + along * Mathf.Clamp01(Vector2.Dot(p - a, along) / length);
                        if ((p - near).sqrMagnitude <= w * w) paved[r * columns + c] = true;
                    }
            }
        }
    }
}
