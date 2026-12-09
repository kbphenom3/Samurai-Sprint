using System.Collections;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Upgrade sounds layered over MVC's engine audio for the player car:
    ///  • Turbo  – spool whistle that follows boost pressure, blow-off valve when you lift.
    ///  • Gearbox – a different shift sound for every transmission stage (stock clunk → race-box crack).
    ///  • Race Box (gearbox LV 4) – straight-cut gear whine whose pitch follows road speed.
    ///  • Exhaust – pops and crackles on lift-off at high RPM and bangs on upshifts once the car is
    ///              tuned; the flames come out of the tailpipes built by NitrousController.
    /// Clips live in Resources/Sfx (see Sfx.Load).
    /// </summary>
    [RequireComponent(typeof(PerformanceBoost))]
    public class CarAudioFX : MonoBehaviour
    {
        [SerializeField] Vector3 exhaustLocal = new Vector3(0.45f, 0.35f, -2.15f);
        [SerializeField, Range(0f, 1f)] float volume = 1f;

        PerformanceBoost perf;
        Rigidbody body;
        AudioSource whistle, whine, oneShot;
        NitrousController fx;
        string lastGear = "";
        float lastThrottle;
        float lastShiftTime = -10f;
        int exhaustLevel;
        Coroutine crackle;

        void Start()
        {
            perf = GetComponent<PerformanceBoost>();
            body = GetComponent<Rigidbody>();
            perf.BlowOff += OnBlowOff;
            fx = GetComponent<NitrousController>();

            oneShot = MakeSource("FX_OneShot", null, false);
            if (perf.HasTurbo) whistle = MakeSource("FX_TurboWhistle", Sfx.Load("turbo_whistle"), true);
            if (perf.GearboxLevel >= Upgrades.MaxLevel) whine = MakeSource("FX_GearWhine", Sfx.Load("gear_whine"), true);

            // how "lively" the exhaust is: any power upgrade wakes it up
            exhaustLevel = perf.EngineLevel + perf.TurboLevel + (perf.GearboxLevel >= 2 ? 1 : 0);

        }

        void OnDestroy()
        {
            if (perf != null) perf.BlowOff -= OnBlowOff;
        }

        AudioSource MakeSource(string name, AudioClip clip, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = exhaustLocal;
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = loop;
            s.playOnAwake = false;
            s.spatialBlend = 0f;     // the player's own car: always heard the same
            s.volume = loop ? 0f : 1f;   // one-shot source: PlayOneShot scales by this
            if (loop && clip != null) s.Play();
            return s;
        }

        void Update()
        {
            var race = RaceController.Current;
            if (race == null) return;
            bool live = race.State == RaceState.Racing || race.State == RaceState.Countdown;
            bool paused = race.State == RaceState.Paused;
            float throttle = MvcBridge.RawThrottle();
            float rpm = race.GaugeRpm / Mathf.Max(1f, race.GaugeMaxRpm);
            float kmh = body != null ? body.linearVelocity.magnitude * 3.6f : 0f;
            float master = paused ? 0f : volume;

            if (whistle != null)
            {
                float b = perf.TurboFraction;
                whistle.volume = master * Mathf.Pow(b, 1.4f) * (0.22f + 0.08f * perf.TurboLevel);
                whistle.pitch = 0.75f + b * 0.65f + rpm * 0.35f;
            }

            if (whine != null)
            {
                float load = Mathf.Lerp(0.55f, 1f, throttle);
                whine.volume = master * Mathf.Clamp01(kmh / 45f) * 0.32f * load;
                whine.pitch = Mathf.Clamp(0.45f + kmh / 110f, 0.45f, 3f);
            }

            if (!live || paused) { lastThrottle = throttle; return; }

            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame) Shot(Sfx.Load("handbrake"), 0.5f * master);

            // ---- gear changes
            string gear = race.Gear;
            if (!string.IsNullOrEmpty(gear) && gear != lastGear && !string.IsNullOrEmpty(lastGear) && Time.time - lastShiftTime > 0.15f)
            {
                bool upshift = IsUpshift(lastGear, gear);
                lastShiftTime = Time.time;
                int stage = Mathf.Clamp(perf.GearboxLevel, 0, 4);
                oneShot.pitch = Random.Range(0.96f, 1.04f);
                Shot(Sfx.Load($"shift_{stage}"), master * (0.55f + 0.1f * stage));
                if (upshift && exhaustLevel >= 3 && rpm > 0.45f && Random.value < 0.35f + 0.1f * exhaustLevel)
                    Pop("bang", 0.75f, 0.06f);
            }
            lastGear = gear;

            // ---- lift-off crackle
            if (exhaustLevel > 0 && lastThrottle > 0.6f && throttle < 0.2f && rpm > 0.5f)
            {
                if (crackle != null) StopCoroutine(crackle);
                crackle = StartCoroutine(Crackle(rpm));
            }
            if (throttle > 0.5f && crackle != null) { StopCoroutine(crackle); crackle = null; }
            lastThrottle = throttle;

        }

        static bool IsUpshift(string from, string to)
        {
            if (int.TryParse(from, out int a) && int.TryParse(to, out int b)) return b > a;
            return from == "N" && to != "R";
        }

        IEnumerator Crackle(float rpm)
        {
            int pops = Random.Range(2, 3 + exhaustLevel * 2);
            float window = Mathf.Lerp(0.5f, 1.4f, rpm) + exhaustLevel * 0.08f;
            float t = 0f;
            yield return new WaitForSeconds(Random.Range(0.04f, 0.12f));
            for (int i = 0; i < pops && t < window; i++)
            {
                bool big = exhaustLevel >= 4 && Random.value < 0.25f;
                Pop(big ? "bang" : $"pop_{Random.Range(1, 4)}", big ? 0.7f : Random.Range(0.35f, 0.7f), big ? 0.06f : 0.03f);
                float gap = Random.Range(0.04f, 0.2f);
                t += gap;
                yield return new WaitForSeconds(gap);
            }
            crackle = null;
        }

        void Pop(string clip, float vol, float flash)
        {
            oneShot.pitch = Random.Range(0.85f, 1.15f);
            Shot(Sfx.Load(clip), vol * volume);
            if (fx != null) fx.Backfire(Mathf.Clamp01(vol * 1.4f) + flash * 4f);
        }

        void Shot(AudioClip clip, float vol)
        {
            if (clip != null && oneShot != null) oneShot.PlayOneShot(clip, vol);
        }

        void OnBlowOff(float amount)
        {
            float lv = perf.TurboLevel;
            oneShot.pitch = Random.Range(0.95f, 1.05f) * (1.08f - 0.06f * lv);   // bigger turbo, deeper whoosh
            Shot(Sfx.Load("bov"), volume * (0.35f + 0.55f * amount));
        }
    }
}
