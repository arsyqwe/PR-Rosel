namespace Rosel.VehicleDynamics
{
    /// <summary>Signals for dashboards and logging. Arrays are ordered FL, FR, RL, RR.
    /// The object is reused every step: copy values you want to keep.</summary>
    public sealed class Telemetry
    {
        public double ax, ay, az;             // m/s^2 (car axes)
        public double beta;                   // sideslip angle (rad)
        public double rpm, enginePower;       // 1/min, W
        public int gear;                      // -1 reverse, 0 neutral
        public double drag, sideForce;        // N
        public double railForce;              // N, push and friction of a guard rail on the body
        public double steerTorque;            // Nm at the steering wheel, before power assist
        public readonly double[] Fx = new double[4], Fy = new double[4], Fz = new double[4];  // N, wheel axes
        public readonly double[] groundGrip = { 1, 1, 1, 1 };   // of the surface under each wheel; 1 = dry asphalt
        public readonly double[] camber = new double[4], steerAngle = new double[4];          // rad
        public readonly double[] travel = new double[4], brake = new double[4];               // m, 0..1
    }
}
