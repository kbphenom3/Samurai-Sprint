using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Racing
{
    /// <summary>
    /// Tail lights that light up under braking, on every car. Uses the car's own brake-light
    /// materials (the MVC cars have them; the Samurai's light texture is split front/rear by the
    /// builder into a "TailLightsSplit" material), glows them red when braking, and adds a soft red
    /// light behind the car. Braking = the player's brake input, or (any car) a hard slow-down.
    /// </summary>
    public class BrakeLights : MonoBehaviour
    {
        [SerializeField] bool isPlayer;

        static readonly Color Red = new Color(1f, 0.04f, 0.02f);
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        readonly List<Material> brakeMats = new List<Material>();
        readonly List<Color> baseEmission = new List<Color>();
        Light glow;
        Vector3 lastPos;
        float lastSpeed, decel, level = -1f, applied = -1f;
        bool ready;

        void Start()
        {
            Collect(false);
            if (brakeMats.Count == 0) Collect(true);   // no dedicated brake lights: use the tail lights
            if (brakeMats.Count == 0) { enabled = false; return; }

            // the glow light sits at the back of the car
            var b = new Bounds(transform.position, Vector3.zero); bool any = false;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || !r.enabled) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            var go = new GameObject("BrakeGlow");
            go.transform.SetParent(transform, false);
            float back = Vector3.Dot(b.extents, new Vector3(Mathf.Abs(transform.forward.x), Mathf.Abs(transform.forward.y), Mathf.Abs(transform.forward.z)));
            go.transform.position = b.center - transform.forward * (back + 0.5f) + Vector3.up * 0.1f;
            glow = go.AddComponent<Light>();
            glow.type = LightType.Point; glow.color = Red; glow.range = 5f; glow.intensity = 0f;
            glow.shadows = LightShadows.None;
            glow.renderMode = LightRenderMode.ForceVertex;   // cheap: no per-pixel cost
            lastPos = transform.position;
            ready = true;
            Apply(0f);
        }

        void Collect(bool tailFallback)
        {
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || !r.enabled) continue;
                var shared = r.sharedMaterials;
                bool hit = false;
                foreach (var m in shared) if (m != null && Match(m.name, tailFallback)) { hit = true; break; }
                if (!hit) continue;
                var inst = r.materials;   // per-car copies
                for (int i = 0; i < inst.Length; i++)
                {
                    if (shared[i] == null || !Match(shared[i].name, tailFallback)) continue;
                    var m = inst[i];
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    brakeMats.Add(m);
                    baseEmission.Add(m.HasProperty(EmissionId) ? m.GetColor(EmissionId) : Color.black);
                }
            }
        }

        static bool Match(string n, bool tailFallback)
        {
            n = n.ToLowerInvariant();
            if (n.Contains("glass") || n.Contains("gloss") || n.Contains("indicator") || n.Contains("reverse") || n.Contains("reflector")) return false;
            if (!tailFallback) return n.Contains("taillightssplit") || n.Contains("brake_light") || n.Contains("brake_center") || n.Contains("tail_brake");
            return n.StartsWith("taillight");
        }

        void FixedUpdate()
        {
            if (!ready) return;
            float dt = Time.fixedDeltaTime;
            float speed = Vector3.Dot(transform.position - lastPos, transform.forward) / dt;
            lastPos = transform.position;
            float d = (lastSpeed - speed) / dt;                 // > 0: slowing down
            lastSpeed = speed;
            decel = Mathf.Lerp(decel, d, 0.25f);
        }

        void Update()
        {
            if (!ready) return;
            // in a replay the buttons fast-forward, so only the recorded slowing-down counts
            bool replay = GameManager.Instance != null && GameManager.Instance.ReplayMode;
            bool braking = (lastSpeed > 2f && decel > 4.5f) || (isPlayer && !replay && BrakeInput() && Time.timeScale > 0f);
            level = Mathf.MoveTowards(Mathf.Max(0f, level), braking ? 1f : 0f, Time.deltaTime * (braking ? 14f : 6f));
            if (Mathf.Abs(level - applied) > 0.01f) Apply(level);
        }

        void Apply(float k)
        {
            applied = k;
            for (int i = 0; i < brakeMats.Count; i++)
                brakeMats[i].SetColor(EmissionId, baseEmission[i] + Red * (0.25f + 5f * k));   // dim running light → bright stop light
            if (glow != null) glow.intensity = 3f * k;
        }

        static bool BrakeInput()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.sKey.isPressed || kb.downArrowKey.isPressed || kb.spaceKey.isPressed)) return true;
            var pad = Gamepad.current;
            return pad != null && (pad.leftTrigger.ReadValue() > 0.2f || pad.buttonSouth.isPressed);
        }
    }
}
