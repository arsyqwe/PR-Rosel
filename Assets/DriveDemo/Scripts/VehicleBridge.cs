using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>
    /// Runs the vehicle model and places the car's objects. Put it on the car's root object,
    /// at road height below the centre of gravity, facing along +Z.
    /// The model owns the motion: no Rigidbody or WheelCollider on the car. It hits guard rails, nothing else.
    /// The road is the flat plane at the start height, or the hills of a GroundSurface.
    /// On hills the model counts metres along the road; the map is 0.3% shorter on an 8% slope, which is ignored.
    /// Model axes x forward, y left, z up become Unity z, -x, y.
    /// </summary>
    public sealed class VehicleBridge : MonoBehaviour
    {
        const double MaxFrameTime = 0.1;   // s; after a hitch the car slows down instead of freezing the game

        [Tooltip("One of the car files in cars/, copied into the project")]
        [SerializeField] TextAsset carFile;
        [SerializeField] bool driverAids = true;
        [Tooltip("Start with ESP in sport mode, which allows wheelspin and a slide")]
        [SerializeField] bool sportMode = true;
        [Tooltip("Hills, and where tarmac ends and grass begins. Empty: flat tarmac everywhere")]
        [SerializeField] GroundSurface track;
        [Tooltip("Visual body, a child of this object and not a parent of the wheels")]
        [SerializeField] Transform body;
        [Tooltip("Visual wheels in the order FL, FR, RL, RR; children of this object")]
        [SerializeField] Transform[] wheels = new Transform[4];

        public VehicleSimulation Simulation { get; private set; }

        /// <summary>Driver input. Steer: road-wheel angle (rad, left positive); pedals 0..1.</summary>
        public double Steer { get; set; }
        public double Throttle { get; set; }
        public double Brake { get; set; }

        readonly Quaternion[] wheelRest = new Quaternion[4];
        readonly double[] spin = new double[4];
        Vector3 startPosition, startAhead, bodyRestPosition;
        Quaternion startRotation, bodyRestRotation;
        double pending;
        string json;
        bool withAids;
        // Tire at the start, above the air (K): settled driving, between 80 and 105 km/h measured 19.7 and 23.6
        // (examples/tire_warmup.py). The best temperature for grip, 75 degC, is only reached by driving hard
        const double TireWarmth = 22.0;
        double? airTemperature;   // null: the day given in the car file

        public string CarFile => carFile != null ? carFile.text : json;

        void Awake()
        {
            if (carFile != null) Initialize(carFile.text, body, wheels, driverAids);
            else enabled = false;
        }

        /// <summary>Set the car up from code instead of the inspector.</summary>
        public void Initialize(string carJson, Transform bodyVisual, Transform[] wheelVisuals, bool withAids = true)
        {
            json = carJson;
            this.withAids = withAids;
            body = bodyVisual;
            wheels = wheelVisuals;
            startPosition = transform.position;
            startRotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            startAhead = startRotation * Vector3.forward;
            if (body != null) { bodyRestPosition = body.localPosition; bodyRestRotation = body.localRotation; }
            for (int i = 0; i < wheels.Length; i++)
                if (wheels[i] != null) wheelRest[i] = wheels[i].localRotation;
            enabled = true;
            ResetCar();
        }

        /// <summary>Puts the car somewhere else; this is its start from now on.</summary>
        public void StartFrom(Vector3 place, Quaternion heading)
        {
            transform.SetPositionAndRotation(place, heading);
            startPosition = place;
            startRotation = Quaternion.Euler(0f, heading.eulerAngles.y, 0f);
            startAhead = startRotation * Vector3.forward;
            ResetCar();
        }

        /// <summary>Air temperature (degC): changes the air density, and how well oil and tires cool.</summary>
        public double AirTemperature
        {
            get => Simulation.Model.Env.T_air;
            set
            {
                airTemperature = value;
                Simulation.Model.Env.T_air = value;
                Simulation.Model.Env.rho_air = null;   // no longer fixed: follows from the temperature
            }
        }

        /// <summary>Back to the start: standing still, first gear, warm oil and tires, or both as cold as
        /// the air. Aids switched off stay off, and the weather stays.</summary>
        public void ResetCar(bool cold = false)
        {
            if (json == null) return;
            DriverAids before = Simulation?.Aids;
            var model = new FourWheelModel(VehicleParams.FromJson(json));
            if (track != null)
                model.Env.ground = (X, Y) =>
                {
                    Vector3 at = startPosition + startRotation * new Vector3(-(float)Y, 0f, (float)X);
                    return track.At(at.x, at.z);
                };
            track?.Follow(startPosition.x, startPosition.z, true);
            if (track != null && track.HasRails)
                model.Env.barrier = (X, Y) =>
                {
                    Vector3 at = startPosition + startRotation * new Vector3(-(float)Y, 0f, (float)X);
                    (double depth, double x, double z) = track.Rail(at.x, at.z);
                    return (depth, x * startAhead.x + z * startAhead.z, z * startAhead.x - x * startAhead.z);
                };
            if (track != null && track.Hilly)
            {
                model.Env.terrain = (X, Y) =>
                {
                    Vector3 at = startPosition + startRotation * new Vector3(-(float)Y, 0f, (float)X);
                    (double x, double z) = track.Slope(at.x, at.z);
                    return (x * startAhead.x + z * startAhead.z, -(x * startAhead.z - z * startAhead.x));
                };
                model.Env.altitude = track.SeaLevelOffset + track.Height(startPosition.x, startPosition.z);
                model.Env.rho_air = null;   // follows from altitude and temperature
            }
            if (airTemperature != null)   // before the start state: brakes begin at air temperature
            {
                model.Env.T_air = airTemperature.Value;
                model.Env.rho_air = null;
            }
            double air = model.Env.T_air;
            Simulation = cold ? new VehicleSimulation(model, withAids, 0.0, air, air, 0.0)
                : new VehicleSimulation(model, withAids, 0.0, air + TireWarmth, boost: 0.0);
            if (Simulation.Aids != null) Simulation.Aids.Sport = before != null ? before.Sport : sportMode;
            if (before != null && Simulation.Aids != null)
            {
                Simulation.Aids.Esp = before.Esp;
                Simulation.Aids.Tcs = before.Tcs;
                Simulation.Aids.Abs = before.Abs;
            }
            Steer = Throttle = Brake = pending = 0.0;
            System.Array.Clear(spin, 0, spin.Length);
            Place();
        }

        void Update() => Advance(Time.deltaTime);

        /// <summary>Advance the model by a frame time (s) in 1 ms steps, then move the objects.</summary>
        public void Advance(double frameTime)
        {
            if (Simulation == null) return;
            const double dt = VehicleSimulation.TimeStep;
            pending += System.Math.Min(frameTime, MaxFrameTime);
            while (pending >= dt)
            {
                if (track != null && track.HasRails)
                {
                    Vector3 at = startPosition + startRotation * new Vector3(-(float)Simulation.State[FourWheelModel.Y], 0f, (float)Simulation.State[FourWheelModel.X]);
                    track.Follow(at.x, at.z);
                }
                Simulation.Step(Steer, Throttle, Brake);
                for (int i = 0; i < 4; i++)
                    spin[i] = (spin[i] + Simulation.State[FourWheelModel.W + i] * dt) % (2.0 * System.Math.PI);
                pending -= dt;
            }
            Place();
        }

        void Place()
        {
            double[] s = Simulation.State;
            FourWheelModel m = Simulation.Model;
            Vector3 at = startPosition + startRotation * new Vector3(-(float)s[FourWheelModel.Y], 0f, (float)s[FourWheelModel.X]);
            Quaternion facing = startRotation * Quaternion.Euler(0f, -Degrees(s[FourWheelModel.PSI]), 0f);
            if (track != null && track.Hilly)   // stand on the slope; roll and pitch of the model are relative to the road
            {
                (double x, double z) = track.Slope(at.x, at.z);
                at.y = (float)track.Height(at.x, at.z);
                var up = new Vector3(-(float)x, 1f, -(float)z);
                facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(facing * Vector3.forward, up), up);
            }
            transform.SetPositionAndRotation(at, facing);

            if (body != null)   // rolls and pitches about the centre of gravity
            {
                var cg = new Vector3(0f, (float)m.P.cg_height, 0f);
                Quaternion lean = Quaternion.Euler(Degrees(s[FourWheelModel.THETA]), 0f, -Degrees(s[FourWheelModel.PHI]));
                body.localPosition = cg + lean * (bodyRestPosition - cg) + Vector3.up * (float)s[FourWheelModel.Z];
                body.localRotation = lean * bodyRestRotation;
            }
            for (int i = 0; i < wheels.Length; i++)
            {
                if (wheels[i] == null) continue;
                wheels[i].localPosition = new Vector3(-(float)m.WheelY[i],
                    (float)(m.Tires[i].radius + s[FourWheelModel.ZU + i]), (float)m.WheelX[i]);
                wheels[i].localRotation = Quaternion.Euler(0f, -Degrees(Simulation.Telemetry.steerAngle[i]), 0f)
                    * Quaternion.Euler(Degrees(spin[i]), 0f, 0f) * wheelRest[i];
            }
        }

        static float Degrees(double radians) => (float)(radians * 180.0 / System.Math.PI);
    }
}
