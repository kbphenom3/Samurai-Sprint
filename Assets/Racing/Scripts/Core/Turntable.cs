using UnityEngine;

namespace Racing
{
    /// <summary>Slowly spins an object (used for the car on the main menu).</summary>
    public class Turntable : MonoBehaviour
    {
        [SerializeField] float degreesPerSecond = 20f;

        void Update()
        {
            transform.Rotate(0f, degreesPerSecond * Time.unscaledDeltaTime, 0f, Space.World);
        }
    }
}
