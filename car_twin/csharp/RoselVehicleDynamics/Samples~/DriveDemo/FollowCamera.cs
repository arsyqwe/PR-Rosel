using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Chase camera: swings in behind the car, a little late, so slides stay visible.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class FollowCamera : MonoBehaviour
    {
        [SerializeField] Transform target;
        [SerializeField] float distance = 6f, height = 2f, lookHeight = 0.9f;
        [Tooltip("Seconds to swing in behind the car")]
        [SerializeField] float lag = 0.25f;

        float yaw, yawRate;

        void Start()
        {
            if (target != null) yaw = target.eulerAngles.y;
        }

        void LateUpdate()
        {
            if (target == null) return;
            yaw = Mathf.SmoothDampAngle(yaw, target.eulerAngles.y, ref yawRate, lag);
            transform.position = target.position + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, height, -distance);
            transform.LookAt(target.position + Vector3.up * lookHeight);
        }
    }
}
