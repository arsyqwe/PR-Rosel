using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>What the car drives on: how high the ground is and how well it grips.</summary>
    public abstract class GroundSurface : MonoBehaviour
    {
        /// <summary>Grip and extra rolling resistance of the ground at a world position.</summary>
        public abstract (double grip, double rolling) At(float x, float z);

        public virtual bool Hilly => false;

        public virtual bool HasRails => false;

        /// <summary>How far a point is past a guard rail (m, 0 or less = clear), and the world direction back to the road.</summary>
        public virtual (double depth, double x, double z) Rail(double x, double z) => (0.0, 0.0, 0.0);

        /// <summary>Tell the surface where the middle of the car is (world x, z), so that it knows on which side of a rail the
        /// car drives. placed: the car was put there and did not drive.</summary>
        public virtual void Follow(double x, double z, bool placed = false) { }

        /// <summary>World y of the ground.</summary>
        public virtual double Height(double x, double z) => 0.0;

        /// <summary>Metres above sea level of world height 0; thinner air costs power and drag.</summary>
        public virtual double SeaLevelOffset => 0.0;

        /// <summary>Rise/run along world x and z.</summary>
        public (double x, double z) Slope(double x, double z)
        {
            const double h = 0.2;
            return ((Height(x + h, z) - Height(x - h, z)) / (2 * h), (Height(x, z + h) - Height(x, z - h)) / (2 * h));
        }
    }
}
