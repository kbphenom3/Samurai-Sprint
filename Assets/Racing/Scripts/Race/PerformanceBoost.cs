using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Racing
{
    /// <summary>
    /// Applies the garage upgrades on top of MVC's physics:
    ///  • Engine tune   – extra acceleration that tapers off towards top speed.
    ///  • Top speed     – keeps pushing past the stock top speed, up to a raised limit.
    ///  • Turbocharger  – a real turbo, not a boost button: boost pressure builds with RPM and throttle
    ///                    after some lag (bigger turbo = more lag, more peak boost), collapses when you
    ///                    lift, and vents through the blow-off valve. Power scales with boost pressure.
    ///  • Transmission  – shorter shift/clutch times in MVC's gearbox (LV 4: Straight-Cut Race Box).
    ///  • NOS           – hold SHIFT (gamepad B): a strong push from a bottle that refills slowly.
    ///                    Each stage holds more and pushes harder; none at stock.
    /// Levels come from the garage (Upgrades); every part has 4 stages.
    /// Also applies the launch boost from a perfect start.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(5000)]
    public class PerformanceBoost : MonoBehaviour
    {
        [Header("Upgrades")]
        [SerializeField] float accelPerEngineLevel = 1.4f;   // m/s² per level
        [SerializeField] float stockTopKmh = 235f;
        [SerializeField] float topKmhPerLevel = 18f;
        [SerializeField] float topSpeedPush = 2.5f;          // m/s² near the top end per level

        [Header("Turbocharger (per level 1/2/3)")]
        [SerializeField] float[] maxBoostBar = { 0.55f, 0.85f, 1.2f, 1.6f };
        [SerializeField] float[] spoolStartRpm = { 0.32f, 0.42f, 0.5f, 0.56f };   // fraction of max RPM where boost starts
        [SerializeField] float[] spoolRate = { 1.7f, 1.15f, 0.8f, 0.7f };        // fraction of full boost per second
        [SerializeField] float accelPerBar = 5.5f;                          // m/s² at full throttle per bar
        [SerializeField] float boostDecay = 4f;

        [Header("Transmission (shift-time factor per level 0-4)")]
        [SerializeField] float[] shiftTimeFactor = { 1f, 0.75f, 0.55f, 0.4f, 0.2f };
        [SerializeField] float accelPerGearboxLevel = 0.35f;

        [Header("NOS (per level 1-4)")]
        [SerializeField] float[] nosSeconds = { 2.5f, 3.5f, 4.5f, 6.5f };
        [SerializeField] float[] nosAccel = { 6f, 7.5f, 9f, 11.5f };
        [SerializeField] float nosRefillPerSecond = 0.045f;   // fraction of the bottle per second

        Rigidbody body;
        MvcBridge bridge;
        int engineLevel, topLevel, turboLevel, gearboxLevel, nosLevel;
        int car;                  // CarCatalog index: top speed, power, weight, drivetrain
        float carPower;
        const float ChassisTopKmh = 235f;   // where the shared chassis tops out on its own
        float nos;                // seconds left in the bottle
        bool nosWasActive;
        float boost;              // 0..1 of this turbo's maximum
        float launchTimer, launchAccel;
        float lastThrottle, lastBlowOff = -10f;

        public bool Active { get; set; }
        public bool HasTurbo => turboLevel > 0;
        public int TurboLevel => turboLevel;
        public int GearboxLevel => gearboxLevel;
        public int EngineLevel => engineLevel;
        /// <summary>Boost as a fraction of the turbo's maximum (HUD bar).</summary>
        public float TurboFraction => boost;
        public float BoostBar => HasTurbo ? boost * maxBoostBar[turboLevel - 1] : 0f;
        public float MaxBoostBar => HasTurbo ? maxBoostBar[turboLevel - 1] : 1f;
        public bool Boosting => boost > 0.6f;
        public MvcBridge Bridge => bridge;
        public bool HasNos => nosLevel > 0;
        public int NosLevel => nosLevel;
        public float NosFraction => HasNos ? nos / nosSeconds[nosLevel - 1] : 0f;
        public bool NosActive { get; private set; }
        /// <summary>NOS started (true) or stopped (false) – for sound.</summary>
        public event Action<bool> NosChanged;

        /// <summary>Blow-off valve vented; argument = boost fraction that was dumped.</summary>
        public event Action<float> BlowOff;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            // read the garage here (not Start) so the HUD sees HasTurbo/HasNos in its own Start
            engineLevel = Upgrades.Level(Part.Engine);
            topLevel = Upgrades.Level(Part.TopSpeed);
            turboLevel = Upgrades.Level(Part.Turbo);
            gearboxLevel = Upgrades.Level(Part.Transmission);
            nosLevel = Upgrades.Level(Part.Nos);
            nos = HasNos ? nosSeconds[nosLevel - 1] : 0f;
            car = CarCatalog.CurrentIndex;
            stockTopKmh = CarCatalog.TopKmh[car];
            carPower = CarCatalog.Power[car] * 0.35f;   // most of the difference now comes from the car's own MVC engine (PlayerBodySelector)
        }

        void Start()
        {
            bridge = MvcBridge.For(gameObject);
            body.mass = CarCatalog.PhysicsMass(car);   // this car's weight on the shared chassis

            if (bridge != null && gearboxLevel > 0)
            {
                float f = shiftTimeFactor[gearboxLevel];
                bridge.ScaleSetting("shiftDelay", f);
                bridge.ScaleSetting("clutchInDelay", f);
                bridge.ScaleSetting("clutchOutDelay", f);
            }
        }

        /// <summary>Extra forward acceleration for a short time (perfect launch).</summary>
        public void Launch(float accel, float seconds, float instantSpeed)
        {
            string drive = CarCatalog.Drive[car];
            float traction = drive == "AWD" ? 1.25f : drive == "FWD" ? 0.9f : 1f;   // AWD launches hardest
            accel *= traction; instantSpeed *= traction;
            launchAccel = accel;
            launchTimer = seconds;
            body.linearVelocity += transform.forward * instantSpeed;
        }

        float RpmFraction(float kmh)
        {
            if (bridge != null && bridge.HasRpm)
            {
                float max = bridge.MaxRpm;
                if (max > 1000f) return Mathf.Clamp01(bridge.Rpm / max);
            }
            return Mathf.Clamp01(kmh / 200f);
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector3 fwd = transform.forward;
            float kmh = Vector3.Dot(body.linearVelocity, fwd) * 3.6f;
            float extra = 0f;

            if (launchTimer > 0f)
            {
                launchTimer -= dt;
                extra += launchAccel;
            }

            float throttle = bridge != null ? bridge.Throttle : MvcBridge.RawThrottle();
#if UNITY_EDITOR
            // editor-only test key: hold F8 = full throttle + NOS (to preview the nitrous effects)
            bool debugNos = Keyboard.current != null && Keyboard.current.f8Key.isPressed;
            if (debugNos) throttle = 1f;
#else
            const bool debugNos = false;
#endif

            if (!Active)
            {
                SetNos(false);
                boost = Mathf.MoveTowards(boost, 0f, boostDecay * dt);
                lastThrottle = throttle;
                if (extra > 0f) body.AddForce(fwd * extra, ForceMode.Acceleration);
                return;
            }

            float limit = stockTopKmh + topLevel * topKmhPerLevel;
            if (throttle > 0.1f && kmh < limit)
            {
                float taper = Mathf.Clamp01(1f - kmh / limit);
                float eng = engineLevel * accelPerEngineLevel + (engineLevel >= Upgrades.MaxLevel ? 1.2f : 0f);
                extra += (eng + carPower + gearboxLevel * accelPerGearboxLevel) * taper * throttle;
                // stages of TOP SPEED, plus however far this car's stock top speed is above the chassis'
                float topPush = topLevel + Mathf.Max(0f, (stockTopKmh - ChassisTopKmh) / topKmhPerLevel);
                if (topPush > 0f && kmh > ChassisTopKmh * 0.7f)
                    extra += topPush * topSpeedPush * throttle;
            }
            else if (kmh > limit + 2f)
                extra -= (kmh - limit) * 0.3f;   // soft limiter: this car (with its stages) tops out here

            if (HasTurbo)
            {
                int i = turboLevel - 1;
                float rpm = RpmFraction(kmh);
                float target = throttle > 0.3f ? Mathf.Clamp01((rpm - spoolStartRpm[i]) / 0.22f) * throttle : 0f;
                boost = target > boost ? Mathf.MoveTowards(boost, target, spoolRate[i] * dt)
                                       : Mathf.MoveTowards(boost, target, boostDecay * dt);

                if (kmh < limit + 10f)
                    extra += accelPerBar * BoostBar * throttle * Mathf.Clamp01(1.15f - kmh / (limit + 30f));

                // lifting off with pressure in the system: the blow-off valve vents it
                if (lastThrottle > 0.5f && throttle < 0.2f && boost > 0.35f && Time.time - lastBlowOff > 0.5f)
                {
                    lastBlowOff = Time.time;
                    BlowOff?.Invoke(boost);
                    boost *= 0.3f;
                }
            }
            lastThrottle = throttle;

            // NOS: fires while held with the throttle down, refills slowly while not in use
            if (HasNos)
            {
                float cap = nosSeconds[nosLevel - 1];
                bool fire = (NosHeld() || debugNos) && throttle > 0.2f && nos > 0f;
                SetNos(fire);
                if (fire)
                {
                    nos = Mathf.Max(0f, nos - dt);
                    extra += nosAccel[nosLevel - 1] * Mathf.Clamp01(1.25f - kmh / (limit + 60f));
                }
                else nos = Mathf.Min(cap, nos + cap * nosRefillPerSecond * dt);
            }

            if (extra != 0f) body.AddForce(fwd * extra, ForceMode.Acceleration);
        }

        void SetNos(bool on)
        {
            NosActive = on;
            if (on != nosWasActive) NosChanged?.Invoke(on);
            nosWasActive = on;
        }

        static bool NosHeld()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)) return true;
            var pad = Gamepad.current;
            return pad != null && pad.buttonEast.isPressed;
        }

        /// <summary>Tops the bottle up by a fraction (e.g. on a lap) – NFS-style reward for driving well.</summary>
        public void RefillNos(float fraction)
        {
            if (HasNos) nos = Mathf.Min(nosSeconds[nosLevel - 1], nos + nosSeconds[nosLevel - 1] * fraction);
        }
    }
}
