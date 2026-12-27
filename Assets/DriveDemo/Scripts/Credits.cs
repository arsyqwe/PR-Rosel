using UnityEngine;
using UnityEngine.InputSystem;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Shows and hides the list of sources with the K key.</summary>
    public sealed class Credits : MonoBehaviour
    {
        [SerializeField] GameObject plate;

        void Start()
        {
            if (plate != null) plate.SetActive(false);
        }

        void Update()
        {
            Keyboard k = Keyboard.current;
            if (plate != null && k != null && k.kKey.wasPressedThisFrame) plate.SetActive(!plate.activeSelf);
        }
    }
}
