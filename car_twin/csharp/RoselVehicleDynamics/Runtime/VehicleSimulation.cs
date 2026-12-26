using System;

namespace Rosel.VehicleDynamics
{
    /// <summary>
    /// The class a game or test bench uses: car, driver aids, state and clock.
    /// Call Step() at 1000 Hz (several times per rendered or physics frame).
    /// </summary>
    public sealed class VehicleSimulation
    {
        public const double TimeStep = 1e-3;   // s; the model is verified at this step

        public readonly FourWheelModel Model;
        public readonly DriverAids Aids;       // null = no aids at all
        public readonly double[] State;        // layout: constants in FourWheelModel
        public readonly Telemetry Telemetry = new Telemetry();
        public double Time => steps * TimeStep;

        readonly double[] pedal = new double[4];
        long steps;

        /// <summary>boost: 1 = turbos already spinning, as with launch control; 0 = engine at idle.</summary>
        public VehicleSimulation(FourWheelModel model, bool withAids = true, double speed = 0.0,
            double? tireTemp = null, double oilTemp = 90.0, double boost = 1.0)
        {
            Model = model;
            Aids = withAids ? new DriverAids(model) : null;
            State = model.InitialState(speed, tireTemp, oilTemp, boost);
        }

        /// <summary>Advance 1 ms. steer: road-wheel angle (rad, left positive); pedals 0..1.</summary>
        public void Step(double steer, double throttle, double brake)
        {
            Model.BeginStep(Time, State, Math.Max(0.0, Math.Min(1.0, throttle)));
            double[] brakes = pedal;
            if (Aids != null)
            {
                Aids.Step(State, steer, throttle, brake, steps == 0 ? 0.0 : TimeStep);
                throttle = Aids.Throttle;
                brakes = Aids.Brake;
            }
            else for (int i = 0; i < 4; i++) pedal[i] = brake;
            Model.Integrate(State, steer, throttle, brakes, TimeStep, Telemetry);
            steps++;
        }
    }
}
