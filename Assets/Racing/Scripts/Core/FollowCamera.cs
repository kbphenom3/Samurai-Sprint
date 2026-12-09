using UnityEngine;
using UnityEngine.InputSystem;

namespace Racing
{
    /// <summary>
    /// Race camera with four views (C / gamepad View button cycles them, the choice is saved):
    ///   0 Chase, 1 Far chase, 2 Hood, 3 Bumper.
    /// Speed-dependent field of view, a kick while the NOS fires, and trauma-based shake on impacts
    /// (AddShake from anywhere; trauma² drives Perlin-noise offsets so small hits stay subtle).
    /// </summary>
    public class FollowCamera : MonoBehaviour
    {
        public static readonly string[] ViewNames = { "CHASE", "FAR CHASE", "HOOD", "BUMPER" };

        [SerializeField] Transform target;
        [SerializeField] Vector3 offset = new Vector3(0f, 2.6f, -6.2f);
        [SerializeField] Vector3 farOffset = new Vector3(0f, 3.6f, -9.5f);
        [SerializeField] Vector3 hoodOffset = new Vector3(0f, 1.32f, 0.15f);
        [SerializeField] Vector3 bumperOffset = new Vector3(0f, 0.62f, 2.35f);
        [SerializeField] float lookHeight = 1.1f;
        [SerializeField] float positionSmoothing = 9f;
        [SerializeField] float rotationSmoothing = 10f;

        [Header("Speed feel")]
        [SerializeField] float baseFov = 60f;
        [SerializeField] float fovPerKmh = 0.06f;
        [SerializeField] float maxSpeedFov = 14f;
        [SerializeField] float nosFov = 10f;
        [SerializeField] float pullBackPerKmh = 0.006f;

        [Header("Shake")]
        [SerializeField] float maxShakeOffset = 0.35f;
        [SerializeField] float maxShakeAngle = 2.5f;
        [SerializeField] float shakeDecay = 1.8f;

        static float trauma;
        public static void AddShake(float amount) => trauma = Mathf.Clamp01(trauma + amount);

        public int Mode { get; private set; }
        public event System.Action<string> ViewChanged;

        Camera cam;
        Rigidbody body;
        PerformanceBoost boost;
        float fov;
        float seed;
        float nosK;   // smoothed 0..1 while the NOS fires

        void Start()
        {
            cam = GetComponent<Camera>();
            if (target != null)
            {
                body = target.GetComponent<Rigidbody>();
                boost = target.GetComponent<PerformanceBoost>();
            }
            fov = baseFov;
            seed = Random.value * 100f;
            Mode = Mathf.Clamp(SaveSystem.Data.cameraMode, 0, ViewNames.Length - 1);
            trauma = 0f;
            Snap();
        }

        void Update()
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool pressed = (kb != null && kb.cKey.wasPressedThisFrame) || (pad != null && pad.selectButton.wasPressedThisFrame);
            if (!pressed || Time.timeScale == 0f) return;
            Mode = (Mode + 1) % ViewNames.Length;
            SaveSystem.Data.cameraMode = Mode;
            SaveSystem.Save();
            Snap();
            ViewChanged?.Invoke(ViewNames[Mode]);
        }

        bool Interior => Mode >= 2;

        /// <summary>Where the chase camera wants to be right now (used to blend in from the race intro).</summary>
        public Pose GameplayPose()
        {
            if (target == null) return new Pose(transform.position, transform.rotation);
            Vector3 pos = DesiredPosition(0f, out _);
            if (Interior) return new Pose(pos, Quaternion.LookRotation(target.forward, target.up));
            float lh = Mode == 1 ? lookHeight + 0.3f : lookHeight;
            return new Pose(pos, Quaternion.LookRotation(target.position + Vector3.up * lh - pos, Vector3.up));
        }

        public void SnapNow() => Snap();

        void Snap()
        {
            if (target == null) return;
            transform.position = DesiredPosition(0f, out _);
            transform.rotation = DesiredRotation();
        }

        Vector3 DesiredPosition(float kmh, out Quaternion heading)
        {
            Vector3 flatForward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 1e-4f) flatForward = transform.forward;
            heading = Quaternion.LookRotation(flatForward.normalized, Vector3.up);
            if (Interior) return target.TransformPoint(Mode == 2 ? hoodOffset : bumperOffset);
            Vector3 off = Mode == 1 ? farOffset : offset;
            off.z -= Mathf.Min(kmh * pullBackPerKmh, 1.2f) + nosK * 1.1f;
            off.y -= nosK * 0.35f;   // drop low and back: the car surges away from the camera
            return target.position + heading * off;
        }

        Quaternion DesiredRotation()
        {
            if (Interior) return Quaternion.LookRotation(target.forward, target.up);
            float lh = Mode == 1 ? lookHeight + 0.3f : lookHeight;
            return Quaternion.LookRotation(target.position + Vector3.up * lh - transform.position, Vector3.up);
        }

        void LateUpdate()
        {
            if (target == null) return;
            float dt = Time.deltaTime;
            float kmh = body != null ? body.linearVelocity.magnitude * 3.6f : 0f;
            bool nos = boost != null && boost.NosActive;
            nosK = Mathf.MoveTowards(nosK, nos ? 1f : 0f, dt * (nos ? 4f : 1.2f));
            if (nos) trauma = Mathf.Max(trauma, 0.17f);   // constant rumble while it fires

            Vector3 desired = DesiredPosition(kmh, out _);
            if (Interior)
            {
                // mounted on the car: follow exactly, only soften the roll/pitch a little
                transform.position = desired;
                transform.rotation = Quaternion.Slerp(transform.rotation, DesiredRotation(), 1f - Mathf.Exp(-25f * dt));
            }
            else
            {
                transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-positionSmoothing * dt));
                transform.rotation = Quaternion.Slerp(transform.rotation, DesiredRotation(), 1f - Mathf.Exp(-rotationSmoothing * dt));
            }

            // impact shake
            if (trauma > 0f && dt > 0f)
            {
                float s = trauma * trauma;
                float t = Time.time * 22f;
                Vector3 o = new Vector3(Mathf.PerlinNoise(seed, t) - 0.5f, Mathf.PerlinNoise(seed + 1f, t) - 0.5f, 0f) * 2f;
                transform.position += transform.rotation * o * (maxShakeOffset * s * (Interior ? 0.4f : 1f));
                transform.rotation *= Quaternion.Euler((Mathf.PerlinNoise(seed + 2f, t) - 0.5f) * 2f * maxShakeAngle * s,
                                                       (Mathf.PerlinNoise(seed + 3f, t) - 0.5f) * 2f * maxShakeAngle * s,
                                                       (Mathf.PerlinNoise(seed + 4f, t) - 0.5f) * 2f * maxShakeAngle * s);
                trauma = Mathf.Max(0f, trauma - shakeDecay * dt);
            }

            if (cam != null)
            {
                float baseF = Interior ? baseFov + 8f : baseFov;
                float goal = baseF + Mathf.Min(kmh * fovPerKmh, maxSpeedFov) + nosK * nosFov;
                fov = Mathf.Lerp(fov, goal, 1f - Mathf.Exp(-4f * dt));
                cam.fieldOfView = fov;
                cam.nearClipPlane = Interior ? 0.05f : 0.3f;
            }
        }
    }
}
