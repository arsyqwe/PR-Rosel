using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Moving details of the car model: brake calipers that follow the wheels without spinning, the steering wheel, and brake lights.</summary>
    [DefaultExecutionOrder(50)]                                // after VehicleBridge has placed the wheels
    public sealed class CarDetails : MonoBehaviour
    {
        [SerializeField] VehicleBridge car;
        [Tooltip("In the order of the wheels: FL, FR, RL, RR")]
        [SerializeField] Transform[] wheels = new Transform[4];
        [SerializeField] Transform[] calipers = new Transform[4];
        [SerializeField] Renderer body;
        [Tooltip("Place of the brake light material on the body")]
        [SerializeField] int brakeLight;
        [SerializeField, ColorUsage(false, true)] Color tailLight = new Color(0.5f, 0.01f, 0.01f), night = new Color(2.6f, 0.05f, 0.035f);
        [SerializeField, ColorUsage(false, true)] Color braking = new Color(13f, 0.45f, 0.25f);
        [Tooltip("Red light that falls on the road behind")]
        [SerializeField] Light[] rear = new Light[0];

        [Tooltip("Turns with the front wheels; the axis points at the driver")]
        [SerializeField] Transform steering;
        [SerializeField] Vector3 axis = Vector3.back;

        [Tooltip("Place of the window glass on the body, and what it is made of seen from the driver's seat")]
        [SerializeField] int glass = -1;
        [SerializeField] Material fromInside;

        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock glow;

        Material fromOutside;

        /// <summary>From the driver's seat the windows are clear; the sky that they mirror is seen from outside only.</summary>
        public void Inside(bool inside)
        {
            if (body == null) return;
            if (glass < 0 || fromInside == null)                 // a car without an interior: nothing but the road is seen
            {
                foreach (Renderer r in GetComponentsInChildren<MeshRenderer>()) r.forceRenderingOff = inside;
                return;
            }
            if (inside == (fromOutside != null)) return;
            Material[] all = body.sharedMaterials;
            (all[glass], fromOutside) = inside ? (fromInside, all[glass]) : (fromOutside, null);
            body.sharedMaterials = all;
        }

        /// <summary>Are the lights of the car on?</summary>
        public bool Lit { get; set; }

        void LateUpdate() => Place();

        public void Place()
        {
            for (int i = 0; i < calipers.Length; i++)
            {
                if (calipers[i] == null || wheels[i] == null) continue;
                calipers[i].localPosition = wheels[i].localPosition;
                calipers[i].localRotation = Quaternion.FromToRotation(Vector3.right, wheels[i].localRotation * Vector3.right);
            }
            if (steering != null && car != null && car.Simulation != null)
                steering.localRotation = Quaternion.AngleAxis(-(float)(car.Steer * Mathf.Rad2Deg * car.Simulation.Model.P.steering_ratio), axis);
            if (body == null || car == null) return;
            glow ??= new MaterialPropertyBlock();
            bool stopping = car.Brake > 0.02;
            glow.SetColor(Emission, stopping ? braking : Lit ? night : tailLight);
            body.SetPropertyBlock(glow, brakeLight);
            foreach (Light l in rear)
            {
                l.enabled = Lit || stopping;
                l.intensity = stopping ? 2.6f : 0.45f;
            }
        }
    }
}
