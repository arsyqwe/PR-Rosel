using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Moving details of the car model: brake calipers that follow the wheels without spinning, and brake lights.</summary>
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

        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock glow;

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
