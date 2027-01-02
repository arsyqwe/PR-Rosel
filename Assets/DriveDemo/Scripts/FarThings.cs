using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Leaves out houses, masts and the like that are too far away to be more than a few pixels. Land itself is always drawn.</summary>
    public sealed class FarThings : MonoBehaviour
    {
        [Tooltip("Farther away than this nothing but land is drawn (m)")]
        [SerializeField] float range = 3500f;
        [Tooltip("What never moves, without the land; written by the scene builder, because a built game no longer knows what is static")]
        [SerializeField] MeshRenderer[] things = new MeshRenderer[0];
        const int Turns = 60;                                      // frames in which each thing is looked at once

        Bounds[] bounds;
        Vector3 before = Vector3.positiveInfinity;
        int turn;

        void LateUpdate()
        {
            if (Camera.main != null) Look(Camera.main.transform.position, false);
        }

        void OnDisable()
        {
            foreach (MeshRenderer r in things) if (r != null) r.forceRenderingOff = false;
            before = Vector3.positiveInfinity;
        }

        /// <summary>Looks at a part of the things each frame, at all of them after a jump.</summary>
        public void Look(Vector3 eye, bool all)
        {
            bounds ??= System.Array.ConvertAll(things, r => r.bounds);
            all |= (eye - before).sqrMagnitude > 100f * 100f;
            before = eye;
            turn = (turn + 1) % Turns;
            for (int k = all ? 0 : turn; k < things.Length; k += all ? 1 : Turns)
            {
                bool far = bounds[k].SqrDistance(eye) > range * range;
                if (things[k] != null && things[k].forceRenderingOff != far) things[k].forceRenderingOff = far;
            }
        }
    }
}
