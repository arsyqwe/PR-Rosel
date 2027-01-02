using UnityEngine;
using UnityEngine.InputSystem;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Behind the car, closer behind it, over the bonnet, or from the driver's seat. Key V: next view, B: look back,
    /// right mouse button or right stick: look around.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class FollowCamera : MonoBehaviour
    {
        public enum View { Far, Near, Bonnet, Driver }

        [SerializeField] Transform target;
        [SerializeField] float distance = 6f, height = 2f, lookHeight = 0.9f;
        [Tooltip("Seconds to swing in behind the car")]
        [SerializeField] float lag = 0.25f;
        [Tooltip("Moves with the springs; the views from the car hang on it")]
        [SerializeField] Transform body;
        [SerializeField] CarSound sound;
        [SerializeField] View view = View.Far;

        // In the body: the driver's eyes, and a place over the bonnet
        static readonly Vector3 Eyes = new Vector3(-0.35f, 1.155f, -0.45f), Bonnet = new Vector3(0f, 1.08f, 1.45f);
        const float Nod = 0.006f;                                  // m the head moves per m/s^2
        Camera lens;
        VehicleBridge car;
        CarDetails details;
        float yaw, yawRate, wide, clip;
        Vector2 look;
        Vector3 head;

        public View Now => view;

        void Start()
        {
            if (target != null) yaw = target.eulerAngles.y;
        }

        public void Set(View next)
        {
            view = next;
            look = Vector2.zero;
            if (target != null) yaw = target.eulerAngles.y;
        }

        void Update()
        {
            if (Keyboard.current != null && Keyboard.current[Key.V].wasPressedThisFrame || Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame)
                Set((View)(((int)view + 1) % 4));
            Vector2 want = Vector2.zero;
            bool held = false;
            if (Mouse.current != null && Mouse.current.rightButton.isPressed && Time.timeScale > 0f)
            {
                held = true;
                want = look + 0.18f * Mouse.current.delta.ReadValue();
            }
            else if (Gamepad.current != null) want = Vector2.Scale(Gamepad.current.rightStick.ReadValue(), new Vector2(130f, 35f));
            want = new Vector2(Mathf.Clamp(want.x, -150f, 150f), Mathf.Clamp(want.y, -35f, 35f));
            look = held ? want : Vector2.Lerp(look, want, 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        void LateUpdate() => Place(Time.deltaTime);

        public void Place(float seconds)
        {
            if (target == null) return;
            if (lens == null)
            {
                lens = GetComponent<Camera>();
                car = target.GetComponent<VehicleBridge>();
                details = target.GetComponent<CarDetails>();
                (wide, clip) = (lens.fieldOfView, lens.nearClipPlane);
            }
            bool back = Keyboard.current != null && Keyboard.current[Key.B].isPressed, aboard = body != null && view >= View.Bonnet;
            var turn = Quaternion.Euler(-look.y, look.x + (back ? 180f : 0f), 0f);
            if (sound != null) sound.Inside = view == View.Driver;
            if (details != null) details.Inside(aboard && view == View.Driver);
            lens.nearClipPlane = aboard ? 0.05f : clip;
            lens.fieldOfView = view == View.Driver ? 58f : wide;
            if (aboard)
            {
                Vector3 pushed = Vector3.zero;                     // the head leans against the acceleration
                if (car != null && car.Simulation != null)
                    pushed = Vector3.ClampMagnitude(new Vector3((float)car.Simulation.Telemetry.ay, 0f, -(float)car.Simulation.Telemetry.ax) * Nod, 0.07f);
                head = Vector3.Lerp(head, pushed, 1f - Mathf.Exp(-6f * seconds));
                // Looking back the driver leans to the middle, past the head rest
                Vector3 at = view == View.Driver ? Eyes + head + (back ? new Vector3(0.28f, 0.04f, 0.15f) : Vector3.zero) : Bonnet;
                transform.SetPositionAndRotation(body.TransformPoint(at), body.rotation * turn * Quaternion.Euler(view == View.Driver ? 4f : 1f, 0f, 0f));
                return;
            }
            bool close = view == View.Near;
            yaw = Mathf.SmoothDampAngle(yaw, target.eulerAngles.y, ref yawRate, close ? 0.6f * lag : lag, Mathf.Infinity, Mathf.Max(seconds, 1e-4f));
            Vector3 middle = target.position + Vector3.up * lookHeight;
            transform.position = middle + Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(Mathf.Clamp(-look.y, -8f, 35f), turn.eulerAngles.y, 0f)
                * new Vector3(0f, (close ? 0.72f * height : height) - lookHeight, close ? -0.72f * distance : -distance);
            transform.LookAt(middle);
        }
    }
}
