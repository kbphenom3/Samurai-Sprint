using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Marks a car as a race participant (player or AI). Put it on the car's root object,
    /// the one with the Rigidbody.
    /// </summary>
    public class Racer : MonoBehaviour
    {
        public string displayName = "Player";
        public bool isPlayer;

        public Rigidbody Body { get; private set; }

        /// <summary>Kinematic AI cars report their own speed here, since their Rigidbody velocity is zero.</summary>
        public float? SpeedOverride { get; set; }

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            if (Body == null) Body = GetComponentInParent<Rigidbody>();
            if (Body == null) Body = GetComponentInChildren<Rigidbody>();
        }

        public float SpeedMs => SpeedOverride ?? (Body != null ? Body.linearVelocity.magnitude : 0f);
        public float SpeedKmh => SpeedMs * 3.6f;
    }
}
