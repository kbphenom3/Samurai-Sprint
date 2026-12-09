using UnityEngine;
using UnityEngine.InputSystem;

namespace Racing
{
    /// <summary>
    /// Arcade-sim handling layer in the spirit of NFS Most Wanted (2005), on top of MVC's physics:
    ///  • Tire grip      – bleeds off sideways slip and turns part of it back into forward speed,
    ///                     so the car carves through corners instead of sliding wide.
    ///  • Yaw stability  – lets the car rotate as fast as the steering asks, but damps any spin
    ///                     beyond that, so lifting or braking mid-corner doesn't swap the ends.
    ///  • Counter-steer  – past ~22° of slide it nudges the nose back toward the direction of travel.
    ///  • Downforce      – pushes the car into the road with speed.
    ///  • Anti-roll      – calms body roll/pitch (suspension).
    /// The handbrake (Space / gamepad A) relaxes the rear grip so you can still throw it into a drift.
    /// Tires and Suspension upgrades raise each effect; level 0 is already stable but loose.
    /// Brake upgrades add stopping power on top of MVC's own brakes.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(5100)]
    public class HandlingAssist : MonoBehaviour
    {
        [Header("Tires (per level 0-4)")]
        [SerializeField] float[] lateralGrip = { 2.4f, 3.1f, 3.8f, 4.6f, 5.8f };    // 1/s: how fast sideways slip is removed
        [SerializeField] float[] slipToForward = { 0.35f, 0.4f, 0.45f, 0.5f, 0.55f };

        [Header("Suspension (per level 0-4)")]
        [SerializeField] float[] yawDamping = { 5f, 6f, 7f, 8f, 10f };               // 1/s on excess yaw
        [SerializeField] float[] downforce = { 1.5f, 2.2f, 2.9f, 3.6f, 4.6f };       // m/s² at 150 km/h
        [SerializeField] float[] rollDamping = { 2f, 3f, 4f, 5f, 6.5f };

        [Header("Brakes (per level 0-4): extra deceleration in m/s²")]
        [SerializeField] float[] brakeDecel = { 0f, 3f, 5f, 7.5f, 10.5f };

        [Header("Steering response")]
        [SerializeField] float maxYawLowSpeed = 2.3f;    // rad/s allowed at low speed
        [SerializeField] float maxYawHighSpeed = 0.85f;  // rad/s allowed at 200 km/h
        [SerializeField] float counterSteerAngle = 22f;
        [SerializeField] float counterSteerRate = 6f;

        Rigidbody body;
        int tires, susp, brakes;
        float handling = 1f;     // this car's grip / stability multiplier (CarCatalog)
        string drive = "RWD";
        readonly RaycastHit[] hits = new RaycastHit[8];

        public bool Active { get; set; } = true;

        void Awake() => body = GetComponent<Rigidbody>();

        void Start()
        {
            tires = Upgrades.Level(Part.Tires);
            susp = Upgrades.Level(Part.Suspension);
            brakes = Upgrades.Level(Part.Brakes);
            int car = CarCatalog.CurrentIndex;
            handling = CarCatalog.Handling[car];
            drive = CarCatalog.Drive[car];
        }

        bool Grounded()
        {
            int n = Physics.RaycastNonAlloc(body.worldCenterOfMass + transform.up * 0.3f, -transform.up, hits, 1.6f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (hits[i].rigidbody != body) return true;
            return false;
        }

        static float SteerInput()
        {
            float s = 0f;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.leftArrowKey.isPressed || kb.aKey.isPressed) s -= 1f;
                if (kb.rightArrowKey.isPressed || kb.dKey.isPressed) s += 1f;
            }
            var pad = Gamepad.current;
            if (pad != null && Mathf.Abs(pad.leftStick.x.ReadValue()) > Mathf.Abs(s)) s = pad.leftStick.x.ReadValue();
            return Mathf.Clamp(s, -1f, 1f);
        }

        static float BrakeInput()
        {
            float b = 0f;
            var kb = Keyboard.current;
            if (kb != null && (kb.downArrowKey.isPressed || kb.sKey.isPressed)) b = 1f;
            var pad = Gamepad.current;
            if (pad != null) b = Mathf.Max(b, pad.leftTrigger.ReadValue());
            return b;
        }

        static bool Handbrake()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.spaceKey.isPressed) return true;
            var pad = Gamepad.current;
            return pad != null && pad.buttonSouth.isPressed;
        }

        void FixedUpdate()
        {
            if (!Active || body.isKinematic || !Grounded()) return;
            var race = RaceController.Current;
            if (race != null && race.State != RaceState.Racing) return;

            float dt = Time.fixedDeltaTime;
            Vector3 up = transform.up;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, up).normalized;
            Vector3 right = Vector3.Cross(up, fwd);
            Vector3 v = body.linearVelocity;
            float forward = Vector3.Dot(v, fwd);
            float lateral = Vector3.Dot(v, right);
            float speed = Mathf.Abs(forward);
            float kmh = speed * 3.6f;
            bool hb = Handbrake();
            float gripScale = hb ? 0.3f : 1f;

            // 1) tire grip: remove part of the sideways slip, give some back as forward speed
            float k = lateralGrip[tires] * handling * gripScale * Mathf.Clamp01(speed / 6f);
            bool onThrottle = MvcBridge.RawThrottle() > 0.5f;
            if (onThrottle && drive == "RWD" && kmh < 120f) k *= 0.93f;   // rear-drive: the tail steps out on power
            if (onThrottle && drive == "AWD") k *= 1.06f;                  // all-wheel drive: pulls itself straight
            float removed = lateral * (1f - Mathf.Exp(-k * dt));
            Vector3 dv = -right * removed;
            // on the throttle, part of the scrubbed slide carries on as forward speed – but never more
            // than the car already had, and never when coasting (no free acceleration from steering)
            if (forward > 1f && MvcBridge.RawThrottle() > 0.1f)
            {
                float before = v.magnitude;
                float after = (v + dv).magnitude;
                float room = Mathf.Max(0f, before - after);
                dv += fwd * Mathf.Min(Mathf.Abs(removed) * slipToForward[tires], room);
            }
            body.AddForce(dv, ForceMode.VelocityChange);

            // 2) yaw stability: allow what the steering asks for, damp anything beyond it
            Vector3 w = body.angularVelocity;
            float yaw = Vector3.Dot(w, up);
            float allowed = Mathf.Lerp(maxYawLowSpeed, maxYawHighSpeed, Mathf.Clamp01(kmh / 200f));
            if (drive == "FWD") allowed *= 0.92f;                              // front-drive: a touch of understeer
            float steer = SteerInput();
            float target = Mathf.Clamp(yaw, -allowed, allowed);
            if (Mathf.Abs(steer) < 0.1f) target *= 0.5f;                        // straightening out
            if (!hb && Mathf.Abs(yaw - target) > 0.01f)
            {
                float newYaw = Mathf.Lerp(yaw, target, 1f - Mathf.Exp(-yawDamping[susp] * handling * dt));
                body.angularVelocity = w + up * (newYaw - yaw);
            }

            // 3) counter-steer assist when the slide gets big
            if (!hb && speed > 5f)
            {
                float slip = Mathf.Atan2(lateral, speed) * Mathf.Rad2Deg;
                if (Mathf.Abs(slip) > counterSteerAngle)
                {
                    float excess = (Mathf.Abs(slip) - counterSteerAngle) * Mathf.Sign(slip);
                    // rotate toward the velocity direction (positive slip = moving right of the nose → yaw right)
                    body.AddTorque(up * (excess * Mathf.Deg2Rad * counterSteerRate * dt), ForceMode.VelocityChange);
                }
            }

            // brake upgrade: extra stopping power on top of MVC's brakes (forward motion only, never reverses)
            float brake = BrakeInput();
            if (brakes > 0 && brake > 0.1f && forward > 2f)
                body.AddForce(-fwd * brakeDecel[brakes] * brake * Mathf.Clamp01(forward / 8f), ForceMode.Acceleration);

            // 4) downforce and 5) anti-roll
            float df = downforce[susp] * Mathf.Min((kmh / 150f) * (kmh / 150f), 2.2f);
            body.AddForce(-up * df, ForceMode.Acceleration);
            Vector3 rollPitch = w - up * Vector3.Dot(w, up);
            body.AddTorque(-rollPitch * (1f - Mathf.Exp(-rollDamping[susp] * dt)), ForceMode.VelocityChange);
        }
    }
}
