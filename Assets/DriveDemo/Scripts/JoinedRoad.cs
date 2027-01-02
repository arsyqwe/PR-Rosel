using UnityEngine;
using UnityEngine.InputSystem;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Two pieces of one road, cut at a line from north to south. The car drives from one to the other without noticing.
    /// Key G: on to the next starting place.</summary>
    public sealed class JoinedRoad : GroundSurface
    {
        [SerializeField] HillRoad west, east;
        [Tooltip("World x of the cut")]
        [SerializeField] float seam;
        [SerializeField] VehicleBridge car;
        [Tooltip("Starting places: x, y, z, turn (degrees)")]
        [SerializeField] Vector4[] starts = new Vector4[0];

        [Tooltip("Name of each starting place")]
        [SerializeField] string[] names = new string[0];

        const double Near = 30.0;                                  // m from the cut where both pieces keep track of the car
        int at;

        public HillRoad On(double x) => x < seam ? west : east;
        public int Starts => starts.Length;
        public int Place => at;
        public string Name(int place) => place < names.Length ? names[place] : (place + 1).ToString();

        public override bool Hilly => true;
        public override bool HasRails => true;
        public override double SeaLevelOffset => west.SeaLevelOffset;
        public override (double grip, double rolling) At(float x, float z) => On(x).At(x, z);
        public override double Height(double x, double z) => On(x).Height(x, z);
        public override (double depth, double x, double z) Rail(double x, double z) => On(x).Rail(x, z);

        public override void Follow(double x, double z, bool placed = false)
        {
            HillRoad here = On(x);
            here.Follow(x, z, placed);
            // The wheels cross the cut before the middle of the car does
            if (System.Math.Abs(x - seam) < Near) (here == west ? east : west).Follow(x, z, true);
        }

        void Update()
        {
            if (Keyboard.current != null && Keyboard.current[Key.G].wasPressedThisFrame && starts.Length > 0) Go((at + 1) % starts.Length);
        }

        public void Go(int place)
        {
            at = place;
            Vector4 s = starts[at];
            car.StartFrom(new Vector3(s.x, s.y, s.z), Quaternion.Euler(0f, s.w, 0f));
        }
    }
}
