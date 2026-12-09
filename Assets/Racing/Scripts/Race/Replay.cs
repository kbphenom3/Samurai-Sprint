using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>The last race, sampled at 30 Hz: every car's position and rotation from GO to the end.</summary>
    public class ReplayData
    {
        public const float Step = 1f / 30f;
        public const int MaxFrames = 30 * 60 * 15;   // 15 minutes
        public string trackId;
        public readonly List<string> names = new List<string>();
        public readonly List<List<Vector3>> pos = new List<List<Vector3>>();
        public readonly List<List<Quaternion>> rot = new List<List<Quaternion>>();
        public int Frames => pos.Count > 0 ? pos[0].Count : 0;
        public float Duration => Mathf.Max(0, Frames - 1) * Step;

        /// <summary>The replay of the last race this session (null before the first one).</summary>
        public static ReplayData Last;
    }

    /// <summary>Added by RaceController at GO: samples all racers until the scene ends.</summary>
    public class ReplayRecorder : MonoBehaviour
    {
        readonly List<Transform> cars = new List<Transform>();
        ReplayData data;
        float acc;

        public void Begin(string trackId, IEnumerable<Racer> racers)
        {
            data = new ReplayData { trackId = trackId };
            foreach (var r in racers)
            {
                if (r == null) continue;
                cars.Add(r.transform);
                data.names.Add(r.gameObject.name);
                data.pos.Add(new List<Vector3>(4096));
                data.rot.Add(new List<Quaternion>(4096));
            }
            ReplayData.Last = data;
            Sample();
        }

        void LateUpdate()
        {
            if (data == null || data.Frames >= ReplayData.MaxFrames) return;
            acc += Time.deltaTime;
            while (acc >= ReplayData.Step) { acc -= ReplayData.Step; Sample(); }
        }

        void Sample()
        {
            for (int i = 0; i < cars.Count; i++)
            {
                var t = cars[i];
                data.pos[i].Add(t != null ? t.position : data.pos[i].Count > 0 ? data.pos[i][data.pos[i].Count - 1] : Vector3.zero);
                data.rot[i].Add(t != null ? t.rotation : data.rot[i].Count > 0 ? data.rot[i][data.rot[i].Count - 1] : Quaternion.identity);
            }
        }
    }

    /// <summary>
    /// Plays ReplayData.Last back in the freshly loaded track: the cars are turned into puppets
    /// (physics and driving off), moved along their recorded paths, and the race camera follows you.
    /// Hold A / Enter to fast-forward, B / Esc to go back to the results.
    /// </summary>
    public class ReplayDirector : MonoBehaviour
    {
        static readonly HashSet<string> keep = new HashSet<string>
            { "Racer", "RimFitter", "BrakeLights", "CarPaint", "PlayerBodySelector", "WheelSpinner", "FollowCamera" };

        readonly List<Transform> cars = new List<Transform>();
        readonly List<int> trackIndex = new List<int>();
        ReplayData data;
        float time;
        TextMeshProUGUI label;
        bool leaving;

        RaceController race;

        public static void Run(RaceController race, List<Racer> racers)
        {
            var d = race.gameObject.AddComponent<ReplayDirector>();
            d.race = race;
            d.Setup(racers);
        }

        void Setup(List<Racer> racers)
        {
            data = ReplayData.Last;
            foreach (var r in racers)
            {
                if (r == null) continue;
                int idx = data.names.IndexOf(r.gameObject.name);
                if (idx < 0) { r.gameObject.SetActive(false); continue; }   // wasn't in that race
                Puppet(r.gameObject);
                cars.Add(r.transform); trackIndex.Add(idx);
            }
            // a TV-style director instead of the chase camera
            var cam = Camera.main;
            if (cam != null && race != null && race.Player != null)
            {
                if (cam.TryGetComponent(out FollowCamera fc)) fc.enabled = false;
                var others = new List<Transform>();
                foreach (var c in cars) if (c != race.Player.transform) others.Add(c);
                cam.gameObject.AddComponent<ReplayCamera>().Init(race.Player.transform, others, FindFirstObjectByType<WaypointPath>());
            }
            // hide the race HUD and pause UI; show our own banner
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas) c.enabled = false;
            BuildBanner();
            Apply(0f);
        }

        static void Puppet(GameObject car)
        {
            foreach (var rb in car.GetComponentsInChildren<Rigidbody>()) { rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None; }
            foreach (var wc in car.GetComponentsInChildren<WheelCollider>()) wc.enabled = false;
            foreach (var b in car.GetComponentsInChildren<MonoBehaviour>())
                if (b != null && !keep.Contains(b.GetType().Name)) b.enabled = false;   // incl. name tags
            foreach (var a in car.GetComponentsInChildren<AudioSource>()) a.Stop();
            foreach (var ps in car.GetComponentsInChildren<ParticleSystem>()) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (car.GetComponent<WheelSpinner>() == null) car.AddComponent<WheelSpinner>();
        }

        void BuildBanner()
        {
            var go = new GameObject("ReplayCanvas", typeof(Canvas), typeof(CanvasScaler));
            var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 50;
            var sc = go.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080);
            var t = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            t.transform.SetParent(go.transform, false);
            var font = FindFirstObjectByType<TextMeshProUGUI>(FindObjectsInactive.Include);
            if (font != null && font != t && font.font != null) t.font = font.font;
            var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -30f); rt.sizeDelta = new Vector2(1400f, 120f);
            t.alignment = TextAlignmentOptions.Center; t.fontSize = 40; t.richText = true;
            label = t;
        }

        void Update()
        {
            if (data == null || leaving) return;
            var kb = Keyboard.current; var pad = Gamepad.current;
            bool exit = (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame))
                     || (pad != null && (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame));
            bool fast = (kb != null && (kb.enterKey.isPressed || kb.spaceKey.isPressed)) || (pad != null && pad.buttonSouth.isPressed);
            time += Time.deltaTime * (fast ? 4f : 1f);
            if (exit || time >= data.Duration + 1.5f) { leaving = true; GameManager.Instance.EndReplay(); return; }
            Apply(time);
            if (label != null)
                label.text = $"<color=#FF3355>●</color> REPLAY  {TimeFormat.Format(Mathf.Min(time, data.Duration))}" +
                             $"\n<size=55%><color=#C8C8D8>{(fast ? "FAST FORWARD x4" : "HOLD A / ENTER: FAST FORWARD")}     B / ESC: BACK TO RESULTS</color></size>";
        }

        void Apply(float t)
        {
            float f = Mathf.Clamp(t / ReplayData.Step, 0f, Mathf.Max(0, data.Frames - 1));
            int a = Mathf.FloorToInt(f), b = Mathf.Min(a + 1, data.Frames - 1);
            float u = f - a;
            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i]; int k = trackIndex[i];
                if (c == null || a >= data.pos[k].Count) continue;
                Vector3 p = Vector3.Lerp(data.pos[k][a], data.pos[k][b], u);
                Quaternion q = Quaternion.Slerp(data.rot[k][a], data.rot[k][b], u);
                c.SetPositionAndRotation(p, q);
            }
        }
    }

    /// <summary>
    /// Replay camera: cuts between TV-style shots every few seconds – chase, trackside (a fixed camera
    /// ahead on the verge that pans and zooms as you pass), helicopter orbit, low tracking shot along
    /// the side, a reverse shot from in front, and a battle shot framing you and a nearby rival.
    /// </summary>
    public class ReplayCamera : MonoBehaviour
    {
        enum Shot { Chase, Trackside, Heli, Side, Front, Battle }

        Transform car;
        List<Transform> rivals;
        WaypointPath path;
        Camera cam;
        Shot shot;
        float shotTime, shotLen, side = 1f, orbit;
        Vector3 fixedPos, lastCarPos, vel;
        Transform rival;
        bool cut = true;
        readonly System.Random rng = new System.Random();

        public void Init(Transform target, List<Transform> others, WaypointPath road)
        {
            car = target; rivals = others; path = road;
            cam = GetComponent<Camera>();
            lastCarPos = car.position;
            Next();
        }

        void Next()
        {
            Shot prev = shot;
            rival = NearestRival(30f);
            for (int tries = 0; tries < 8; tries++)
            {
                int roll = rng.Next(100);
                shot = rival != null && roll < 30 ? Shot.Battle
                     : roll < 45 ? Shot.Trackside : roll < 60 ? Shot.Chase : roll < 72 ? Shot.Side
                     : roll < 84 ? Shot.Heli : roll < 93 ? Shot.Front : Shot.Trackside;
                if (shot != prev) break;
            }
            if (shot == Shot.Battle && rival == null) shot = Shot.Chase;
            shotTime = 0f;
            shotLen = shot == Shot.Trackside ? 7f : 3.5f + (float)rng.NextDouble() * 3f;
            side = rng.Next(2) == 0 ? -1f : 1f;
            orbit = (float)rng.NextDouble() * 360f;
            if (shot == Shot.Trackside) PlaceTrackside();
            cut = true;
        }

        void PlaceTrackside()
        {
            float speed = Mathf.Max(15f, vel.magnitude);
            if (path != null && path.Length > 1f)
            {
                float d = path.ClosestDistance(car.position) + speed * 2.2f + 20f;
                if (path.Loop) d = Mathf.Repeat(d, path.Length); else d = Mathf.Min(d, path.Length);
                Vector3 p = path.GetPoint(d), dir = path.GetDirection(d);
                Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
                // try both verges: the camera must sit above the ground and see the road (not inside a hillside)
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    float s = attempt % 2 == 0 ? side : -side;
                    float off = attempt < 2 ? 9f + (float)rng.NextDouble() * 5f : 5f;
                    Vector3 c = p + right * s * off + Vector3.up * (1.2f + (float)rng.NextDouble() * 3f);
                    if (Physics.Raycast(c + Vector3.up * 60f, Vector3.down, out RaycastHit g, 120f, ~0, QueryTriggerInteraction.Ignore) && g.point.y > c.y - 0.8f)
                        c.y = g.point.y + 1.2f;
                    if (!Physics.Linecast(c, p + Vector3.up * 1.6f, out RaycastHit h, ~0, QueryTriggerInteraction.Ignore) || h.distance > off * 0.9f)
                    { fixedPos = c; return; }
                }
                fixedPos = p + Vector3.up * 6f + right * side * 3f;   // nothing clear: up high over the verge
            }
            else fixedPos = car.position + car.forward * 40f + car.right * side * 10f + Vector3.up * 2f;
        }

        Transform NearestRival(float within)
        {
            Transform best = null; float bd = within * within;
            if (rivals == null) return null;
            foreach (var r in rivals)
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                float d = (r.position - car.position).sqrMagnitude;
                if (d < bd) { bd = d; best = r; }
            }
            return best;
        }

        void LateUpdate()
        {
            if (car == null || cam == null) return;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            Vector3 v = (car.position - lastCarPos) / dt;
            lastCarPos = car.position;
            if (v.sqrMagnitude < 4000f) vel = Vector3.Lerp(vel, v, 1f - Mathf.Exp(-6f * dt));   // ignore teleports
            Vector3 fwd = vel.sqrMagnitude > 1f ? vel.normalized : car.forward;
            fwd.y = 0f; if (fwd.sqrMagnitude < 0.01f) fwd = car.forward; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 aim = car.position + Vector3.up * 0.8f;

            shotTime += dt;
            bool over = shotTime > shotLen;
            if (shot == Shot.Trackside)
            {
                // hold until the car is well past the camera
                Vector3 to = car.position - fixedPos;
                over = shotTime > 2f && (Vector3.Dot(to, fwd) > 25f || to.magnitude > 140f) || shotTime > 12f;
            }
            if (over) Next();

            Vector3 pos; Vector3 look = aim; float fov = 60f; float follow = 6f;
            switch (shot)
            {
                case Shot.Trackside:
                    pos = fixedPos; follow = 100f;
                    float dist = Vector3.Distance(pos, aim);
                    fov = Mathf.Clamp(Mathf.Atan2(4.5f, dist) * 2f * Mathf.Rad2Deg, 12f, 65f);   // keep the car a similar size
                    break;
                case Shot.Heli:
                    orbit += 18f * dt;
                    pos = aim + Quaternion.Euler(0f, orbit, 0f) * new Vector3(0f, 0f, -16f) + Vector3.up * 11f + vel * 0.15f;
                    fov = 50f; follow = 4f;
                    break;
                case Shot.Side:
                    pos = car.position + right * side * 4.2f + fwd * Mathf.Sin(shotTime * 0.6f) * 2.5f + Vector3.up * 0.45f;
                    look = aim + fwd * 1.5f; fov = 55f; follow = 10f;
                    break;
                case Shot.Front:
                    pos = car.position + fwd * 9f + right * side * 1.6f + Vector3.up * 0.9f;
                    fov = 48f; follow = 9f;
                    break;
                case Shot.Battle:
                    if (rival == null) { Next(); return; }
                    Vector3 mid = (aim + rival.position + Vector3.up * 0.8f) * 0.5f;
                    float sep = Vector3.Distance(car.position, rival.position);
                    pos = mid - fwd * (9f + sep * 0.6f) + right * side * 3.5f + Vector3.up * (2.5f + sep * 0.08f);
                    look = mid; fov = 55f; follow = 5f;
                    break;
                default:   // chase
                    pos = car.position - fwd * 6.5f + Vector3.up * 2.4f;
                    look = aim + fwd * 3f; fov = 62f + Mathf.Clamp01(vel.magnitude / 70f) * 10f; follow = 8f;
                    break;
            }

            // never behind a wall or inside a hillside: pull in to the first thing between car and camera
            if (shot != Shot.Trackside && Physics.Linecast(aim, pos, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(car) && (rival == null || !hit.transform.IsChildOf(rival)))
            {
                if (shot == Shot.Side && shotTime < 0.1f) { side = -side; }   // try the open side next frame
                pos = hit.point + (aim - pos).normalized * 0.6f + Vector3.up * 0.3f;
            }

            float k = cut ? 1f : 1f - Mathf.Exp(-follow * dt);
            transform.position = Vector3.Lerp(transform.position, pos, k);
            var want = Quaternion.LookRotation((look - transform.position).normalized, Vector3.up);
            transform.rotation = cut ? want : Quaternion.Slerp(transform.rotation, want, 1f - Mathf.Exp(-10f * dt));
            cam.fieldOfView = cut ? fov : Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-5f * dt));
            cut = false;
        }
    }
}
