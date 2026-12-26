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
        [SerializeField, ColorUsage(false, true)] Color tailLight = new Color(0.5f, 0.01f, 0.01f);
        [SerializeField, ColorUsage(false, true)] Color braking = new Color(7f, 0.25f, 0.15f);

        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock glow;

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
            glow.SetColor(Emission, car.Brake > 0.02 ? braking : tailLight);
            body.SetPropertyBlock(glow, brakeLight);
        }
    }
}
