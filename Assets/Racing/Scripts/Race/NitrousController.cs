using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Racing
{
    /// <summary>
    /// Exhaust, taillight and nitrous effects for the player car. Builds this hierarchy at startup,
    /// placed from the painted body's real bounds so the outlets sit at the back bumper:
    ///
    ///   Customization/Installed_Exhaust/Exhaust_Mesh
    ///                                  /Outlet_01|02/Nitrous_Core, Nitrous_OuterFlame, Exhaust_Backfire, Exhaust_Light
    ///   Taillights/Left_LightTrail, Right_LightTrail      (TrailRenderer per taillight)
    ///   Audio/Nitrous_Activation, Nitrous_Loop, Nitrous_End
    ///   NOS_Sparks (glowing particles), and on the camera: NOS_SpeedLines + a post-processing Volume
    ///
    /// Everything is driven by one smoothed value, Intensity (0..1), which rises while the NOS fires
    /// and falls off after it stops, so flames, trails, bloom, blur, lens distortion and speed lines
    /// all fade together. Backfire() is also used by CarAudioFX for lift-off pops.
    /// </summary>
    [RequireComponent(typeof(PerformanceBoost))]
    [DefaultExecutionOrder(5200)]
    public class NitrousController : MonoBehaviour
    {
        bool nosWasOn;
        [SerializeField] Material additive;      // URP Particles/Unlit, additive, soft glow texture
        [SerializeField] Material chrome;
        [SerializeField] Color coreColor = new Color(0.6f, 0.8f, 1f);
        [SerializeField] Color outerColor = new Color(0.45f, 0.3f, 1f);
        [SerializeField] Color backfireColor = new Color(1f, 0.5f, 0.12f);
        [SerializeField] Color trailColor = new Color(1f, 0.06f, 0.04f);
        [SerializeField] float riseTime = 0.15f, fallTime = 0.8f;

        PerformanceBoost perf;
        Rigidbody body;
        ParticleSystem[] core = new ParticleSystem[2], outer = new ParticleSystem[2], backfire = new ParticleSystem[2];
        Light[] lights = new Light[2];
        TrailRenderer[] trails = new TrailRenderer[2];
        ParticleSystem sparks, speedLines;
        Volume volume;
        AudioSource sActivate, sLoop, sEnd;
        float flash;

        /// <summary>The additive glow material (rivals borrow it for their nitrous flames).</summary>
        public Material AdditiveMaterial => additive;

        /// <summary>0 = off, 1 = full nitrous; smoothed both ways.</summary>
        public float Intensity { get; private set; }

        void Awake()
        {
            perf = GetComponent<PerformanceBoost>();
            body = GetComponent<Rigidbody>();
        }

        void Start()
        {
            Build();
            perf.NosChanged += OnNos;
        }

        void OnDestroy()
        {
            if (perf != null) perf.NosChanged -= OnNos;
            if (volume != null) Destroy(volume.gameObject);
            if (speedLines != null) Destroy(speedLines.gameObject);
        }

        // ------------------------------------------------------------------ setup

        Bounds LocalBodyBounds()
        {
            var paint = GetComponent<CarPaint>();
            var list = paint != null ? paint.BodyRenderers() : null;
            bool any = false;
            var b = new Bounds();
            if (list != null)
                foreach (var r in list)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        Vector3 p = transform.InverseTransformPoint(r.transform.TransformPoint(c));
                        if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                    }
                }
            if (!any) b = new Bounds(new Vector3(0f, 0.75f, 0f), new Vector3(1.8f, 1.2f, 4.4f));
            return b;
        }

        void Build()
        {
            Bounds bb = LocalBodyBounds();
            float w = bb.size.x, h = bb.size.y;
            Quaternion back = Quaternion.LookRotation(-Vector3.forward, Vector3.up);

            var custom = Child(transform, "Customization");
            var exhaust = Child(custom, "Installed_Exhaust");
            var meshRoot = Child(exhaust, "Exhaust_Mesh");
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                Vector3 pos = new Vector3(bb.center.x + side * w * 0.27f, bb.min.y + h * 0.17f, bb.min.z + 0.02f);

                // chrome tailpipe tip
                var pipe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(pipe.GetComponent<Collider>());
                pipe.name = $"Tip_0{i + 1}";
                pipe.transform.SetParent(meshRoot, false);
                pipe.transform.localPosition = pos + new Vector3(0f, 0f, 0.1f);
                pipe.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                pipe.transform.localScale = new Vector3(0.11f, 0.12f, 0.11f);
                if (chrome != null) pipe.GetComponent<Renderer>().sharedMaterial = chrome;
                pipe.GetComponent<Renderer>().enabled = false;   // the bodies have their own exhausts: only the flames/backfire show here

                var outlet = Child(exhaust, $"Outlet_0{i + 1}");
                outlet.localPosition = pos - new Vector3(0f, 0f, 0.04f);
                outlet.localRotation = back;

                core[i] = Flame(outlet, "Nitrous_Core", coreColor, 0.16f, 0.09f, 11f, true);
                outer[i] = Flame(outlet, "Nitrous_OuterFlame", outerColor, 0.3f, 0.2f, 7f, false);
                backfire[i] = Burst(outlet, "Exhaust_Backfire", backfireColor);
                var lgo = Child(outlet, "Exhaust_Light");
                lgo.localPosition = new Vector3(0f, 0f, 0.35f);
                lights[i] = lgo.gameObject.AddComponent<Light>();
                lights[i].type = LightType.Point;
                lights[i].range = 6f;
                lights[i].intensity = 0f;
                lights[i].shadows = LightShadows.None;
            }

            var tail = Child(transform, "Taillights");
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                var t = Child(tail, i == 0 ? "Left_LightTrail" : "Right_LightTrail");
                t.localPosition = new Vector3(bb.center.x + side * w * 0.38f, bb.min.y + h * 0.56f, bb.min.z + 0.08f);
                var tr = t.gameObject.AddComponent<TrailRenderer>();
                tr.sharedMaterial = additive;
                tr.time = 0.2f;
                tr.minVertexDistance = 0.08f;
                tr.widthMultiplier = 0.11f;
                tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f));
                tr.shadowCastingMode = ShadowCastingMode.Off;
                tr.receiveShadows = false;
                tr.alignment = LineAlignment.View;
                tr.numCapVertices = 2;
                tr.emitting = false;
                trails[i] = tr;
            }

            sparks = Sparks(transform);
            sparks.transform.localPosition = new Vector3(bb.center.x, bb.min.y + h * 0.25f, bb.min.z - 0.3f);

            var audio = Child(transform, "Audio");
            sActivate = Source(audio, "Nitrous_Activation", "nos_start", false);
            sLoop = Source(audio, "Nitrous_Loop", "nos_loop", true);
            sEnd = Source(audio, "Nitrous_End", "nos_end", false);

            BuildCameraFX();
        }

        void BuildCameraFX()
        {
            var cam = Camera.main;
            if (cam == null) { var f = FindFirstObjectByType<FollowCamera>(); if (f != null) cam = f.GetComponent<Camera>(); }
            if (cam == null) return;

            // light streaks rushing past the lens
            var go = new GameObject("NOS_SpeedLines");
            go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 28f);
            go.transform.localRotation = Quaternion.LookRotation(-Vector3.forward);
            speedLines = go.AddComponent<ParticleSystem>();
            speedLines.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = speedLines.main;
            main.loop = true; main.playOnAwake = false;
            main.startLifetime = 0.45f; main.startSpeed = 70f; main.startSize = 0.06f;
            main.startColor = new Color(0.75f, 0.85f, 1f, 0.55f);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 400;
            var em = speedLines.emission; em.rateOverTime = 0f;
            var sh = speedLines.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 0f; sh.radius = 9f; sh.radiusThickness = 0.35f;
            var col = speedLines.colorOverLifetime; col.enabled = true; col.color = Fade(Color.white, 0.2f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = additive;
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.09f; r.lengthScale = 1f;
            speedLines.Play();

            // nitrous post-processing, blended in by Intensity
            var vgo = new GameObject("NOS_Volume");
            volume = vgo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50f;
            volume.weight = 0f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var mb = profile.Add<MotionBlur>(true); mb.intensity.Override(1f); mb.clamp.Override(0.12f); mb.quality.Override(MotionBlurQuality.High);
            var bloom = profile.Add<Bloom>(true); bloom.intensity.Override(2.6f); bloom.threshold.Override(0.75f); bloom.scatter.Override(0.75f);
            var ca = profile.Add<ChromaticAberration>(true); ca.intensity.Override(0.65f);
            var ld = profile.Add<LensDistortion>(true); ld.intensity.Override(-0.22f); ld.scale.Override(1.02f);
            var adj = profile.Add<ColorAdjustments>(true); adj.postExposure.Override(0.35f); adj.saturation.Override(18f);
            var vg = profile.Add<Vignette>(true); vg.intensity.Override(0.42f); vg.color.Override(new Color(0.08f, 0.04f, 0.25f));
            volume.profile = profile;
        }

        // ------------------------------------------------------------------ runtime

        void OnNos(bool on)
        {
            if (on)
            {
                if (sActivate != null && sActivate.clip != null) sActivate.Play();
                FollowCamera.AddShake(0.3f);
                Backfire(1f);
            }
            else if (sEnd != null && sEnd.clip != null) sEnd.Play();
        }

        void Update()
        {
            if (core[0] == null) return;
            float dt = Time.deltaTime;
            bool on = perf.NosActive;
            // one low thump as the nitrous kicks in (no continuous buzz: the high motor whines)
            if (on && !nosWasOn) Rumble.Pulse(0.45f, 0f, 0.35f);
            nosWasOn = on;
            Intensity = Mathf.MoveTowards(Intensity, on ? 1f : 0f, dt / (on ? riseTime : fallTime));
            float k = Intensity;
            float kmh = body.linearVelocity.magnitude * 3.6f;

            for (int i = 0; i < 2; i++)
            {
                var e1 = core[i].emission; e1.rateOverTime = on ? 160f : 0f;
                var e2 = outer[i].emission; e2.rateOverTime = on ? 90f : 0f;
                var m1 = core[i].main; m1.startSpeedMultiplier = 9f + kmh * 0.03f;

                float flicker = 0.75f + 0.25f * Mathf.PerlinNoise(Time.time * 30f, i * 3.1f);
                Color lc = Color.Lerp(backfireColor, new Color(0.45f, 0.55f, 1f), k);
                lights[i].color = lc;
                lights[i].intensity = Mathf.Max(k * 5f * flicker, flash * 7f);

                // taillight trails: follow the car's real path; longer, wider and brighter on nitrous
                var tr = trails[i];
                tr.emitting = kmh > 25f;
                tr.time = Mathf.Lerp(0.18f, 0.6f, k);
                tr.widthMultiplier = Mathf.Lerp(0.1f, 0.17f, k);
                float a = Mathf.Lerp(0.55f, 1f, k);
                tr.colorGradient = Fade(trailColor * Mathf.Lerp(1f, 1.6f, k), a);
            }
            flash = Mathf.MoveTowards(flash, 0f, dt * 10f);

            var se = sparks.emission; se.rateOverTime = 80f * k;
            if (speedLines != null) { var sle = speedLines.emission; sle.rateOverTime = 260f * k * Mathf.Clamp01(kmh / 80f); }
            if (volume != null) volume.weight = k;
            if (sLoop != null && sLoop.clip != null) sLoop.volume = Mathf.Lerp(0f, 0.6f, k) * (on ? 1f : 0.4f);
        }

        /// <summary>Flame burst and flash from both outlets (lift-off pops, upshift bangs, NOS hit).</summary>
        public void Backfire(float strength)
        {
            for (int i = 0; i < 2; i++)
                if (backfire[i] != null) backfire[i].Emit(Mathf.RoundToInt(Random.Range(4, 9) * Mathf.Clamp(strength, 0.3f, 1.5f)));
            flash = Mathf.Max(flash, Mathf.Clamp01(strength));
        }

        // ------------------------------------------------------------------ builders

        static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static Gradient Fade(Color c, float alpha)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                      new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(alpha * 0.5f, 0.4f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        ParticleSystem NewSystem(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = additive;
            return ps;
        }

        ParticleSystem Flame(Transform parent, string name, Color color, float size, float life, float speed, bool attached)
        {
            var ps = NewSystem(parent, name);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life);
            main.startSpeed = speed;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.7f, size);
            main.startColor = color;
            main.simulationSpace = attached ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.maxParticles = 300;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = attached ? 4f : 9f; sh.radius = 0.03f;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.2f)));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 0.35f), new GradientColorKey(color * 0.6f, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = attached ? 0.03f : 0.02f;
            r.lengthScale = 1.6f;
            ps.Play();
            return ps;
        }

        ParticleSystem Burst(Transform parent, string name, Color color)
        {
            var ps = NewSystem(parent, name);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 18f; sh.radius = 0.04f;
            var col = ps.colorOverLifetime; col.enabled = true; col.color = Fade(Color.white, 1f);
            ps.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        ParticleSystem Sparks(Transform parent)
        {
            var ps = NewSystem(parent, "NOS_Sparks");
            var main = ps.main;
            main.loop = true; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.5f, 0.8f, 1f), new Color(0.8f, 0.4f, 1f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.05f;
            main.maxParticles = 400;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(1.4f, 0.4f, 0.4f);
            var col = ps.colorOverLifetime; col.enabled = true; col.color = Fade(Color.white, 1f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.6f; noise.frequency = 1.5f;
            ps.Play();
            return ps;
        }

        static AudioSource Source(Transform parent, string name, string clip, bool loop)
        {
            var s = Child(parent, name).gameObject.AddComponent<AudioSource>();
            s.clip = Sfx.Load(clip);
            s.loop = loop;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.volume = loop ? 0f : 0.8f;
            if (loop && s.clip != null) s.Play();
            return s;
        }
    }
}
