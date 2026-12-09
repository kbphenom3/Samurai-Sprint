using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>
    /// Pre-race flyover, played before the countdown:
    ///   1. a slow high orbit over the whole circuit with the title card (name, lap length, laps,
    ///      total distance, rivals),
    ///   2. a low sweep down the opening stretch towards the grid,
    ///   3. a smooth blend into the chase camera, then the countdown starts.
    /// Letterbox bars, HUD hidden, skippable (Enter / Space / Esc / A). Plays in full the first time
    /// a track is loaded in a session; restarts go straight to the countdown.
    /// Built entirely at runtime – no scene setup needed.
    /// </summary>
    public class RaceIntro : MonoBehaviour
    {
        static readonly HashSet<string> seenThisSession = new HashSet<string>();

        public static bool ShouldPlay(string trackId) => !string.IsNullOrEmpty(trackId) && !seenThisSession.Contains(trackId);

        public bool Done { get; private set; }

        RaceController race;
        WaypointPath path;
        Camera cam;
        FollowCamera follow;
        Canvas hudCanvas;
        bool skip;

        // overlay
        Canvas overlay;
        RectTransform barTop, barBottom;
        CanvasGroup titleGroup;

        public static RaceIntro Play(RaceController race)
        {
            var go = new GameObject("RaceIntro");
            var intro = go.AddComponent<RaceIntro>();
            intro.race = race;
            if (race.Level != null) seenThisSession.Add(race.Level.trackId);
            return intro;
        }

        IEnumerator Start()
        {
            path = FindFirstObjectByType<WaypointPath>(FindObjectsInactive.Include);
            cam = Camera.main;
            follow = cam != null ? cam.GetComponent<FollowCamera>() : null;
            if (path == null || cam == null || path.Length <= 1f || race.Player == null) { Done = true; Destroy(gameObject); yield break; }

            var hud = FindFirstObjectByType<HUDController>(FindObjectsInactive.Include);
            hudCanvas = hud != null ? hud.GetComponentInParent<Canvas>() : null;
            if (hudCanvas != null) hudCanvas.enabled = false;
            if (follow != null) follow.enabled = false;

            float oldFar = cam.farClipPlane, oldFov = cam.fieldOfView;
            bool oldFog = RenderSettings.fog;
            BuildOverlay();

            // ---- track geometry
            var pts = new List<Vector3>();
            for (float d = 0f; d < path.Length; d += Mathf.Max(5f, path.Length / 400f)) pts.Add(path.GetPoint(d));
            Vector3 min = pts[0], max = pts[0];
            foreach (var p in pts) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            Vector3 centre = (min + max) * 0.5f;
            float extent = Mathf.Max(max.x - min.x, max.z - min.z) * 0.5f + 30f;
            float startD = path.ClosestDistance(race.Player.transform.position);

            // ---- shot 1: high orbit over the whole track + title card
            cam.farClipPlane = Mathf.Max(oldFar, extent * 6f);
            cam.fieldOfView = 50f;
            RenderSettings.fog = false;   // mist would white out the overview
            Sfx.Play("intro_hit", 0.8f);
            float orbitTime = 4.2f;
            float a0 = Mathf.Atan2(race.Player.transform.position.z - centre.z, race.Player.transform.position.x - centre.x) * Mathf.Rad2Deg + 200f;
            for (float t = 0f; t < orbitTime && !skip; t += Time.deltaTime)
            {
                float k = t / orbitTime;
                float ang = (a0 + Mathf.Lerp(0f, 40f, Ease(k))) * Mathf.Deg2Rad;
                float dist = extent * Mathf.Lerp(1.55f, 1.3f, k);
                float height = extent * Mathf.Lerp(1.05f, 0.85f, k);
                cam.transform.position = centre + new Vector3(Mathf.Cos(ang) * dist, height, Mathf.Sin(ang) * dist);
                cam.transform.rotation = Quaternion.LookRotation(centre - cam.transform.position, Vector3.up);
                Bars(Mathf.Clamp01(t / 0.5f));
                titleGroup.alpha = Mathf.Clamp01((t - 0.35f) / 0.5f) * Mathf.Clamp01((orbitTime - t) / 0.5f);
                PollSkip();
                yield return null;
            }
            titleGroup.alpha = 0f;
            RenderSettings.fog = oldFog;
            cam.fieldOfView = oldFov;

            // ---- shot 2: low sweep down the opening stretch, towards the grid
            if (!skip)
            {
                Sfx.Play("whoosh", 0.7f);
                float sweep = Mathf.Min(340f, path.Length * 0.25f);
                float sweepTime = 3.2f;
                for (float t = 0f; t < sweepTime && !skip; t += Time.deltaTime)
                {
                    float k = Ease(t / sweepTime);
                    float d = startD + Mathf.Lerp(sweep, 22f, k);
                    if (!path.Loop) d = Mathf.Clamp(d, 0f, path.Length);
                    Vector3 dir = path.GetDirection(d);
                    Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
                    Vector3 pos = path.GetPoint(d) + Vector3.up * Mathf.Lerp(9f, 3.2f, k) + right * Mathf.Lerp(6f, 3f, k);
                    Vector3 look = path.GetPoint(Mathf.Max(0f, d - 45f)) + Vector3.up * 1.2f;
                    cam.transform.position = pos;
                    cam.transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
                    PollSkip();
                    yield return null;
                }
            }

            // ---- blend into the chase camera
            Vector3 fromPos = cam.transform.position;
            Quaternion fromRot = cam.transform.rotation;
            Pose goal = follow != null ? follow.GameplayPose() : new Pose(cam.transform.position, cam.transform.rotation);
            float blend = skip ? 0.35f : 0.9f;
            for (float t = 0f; t < blend; t += Time.deltaTime)
            {
                float k = Ease(t / blend);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(fromPos, goal.position, k), Quaternion.Slerp(fromRot, goal.rotation, k));
                Bars(1f - k);
                titleGroup.alpha = Mathf.Min(titleGroup.alpha, 1f - k);
                yield return null;
            }

            cam.farClipPlane = oldFar;
            cam.fieldOfView = oldFov;
            RenderSettings.fog = oldFog;
            if (follow != null) { follow.enabled = true; follow.SnapNow(); }
            if (hudCanvas != null) hudCanvas.enabled = true;
            Destroy(overlay.gameObject);
            Done = true;
            Destroy(gameObject);
        }

        void PollSkip()
        {
            var kb = Keyboard.current; var pad = Gamepad.current;
            if ((kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) ||
                (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)))
                skip = true;
        }

        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        void Bars(float k)
        {
            float h = 110f * Mathf.Clamp01(k);
            barTop.sizeDelta = new Vector2(0f, h);
            barBottom.sizeDelta = new Vector2(0f, h);
        }

        void BuildOverlay()
        {
            var go = new GameObject("RaceIntroOverlay");
            overlay = go.AddComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 50;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            barTop = Bar(go.transform, "BarTop", 1f);
            barBottom = Bar(go.transform, "BarBottom", 0f);

            var font = FindFirstObjectByType<TextMeshProUGUI>(FindObjectsInactive.Include)?.font;
            var title = new GameObject("Title", typeof(RectTransform), typeof(CanvasGroup));
            title.transform.SetParent(go.transform, false);
            var tr = (RectTransform)title.transform;
            tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0f);
            tr.pivot = new Vector2(0.5f, 0f);
            tr.anchoredPosition = new Vector2(0f, 150f);
            tr.sizeDelta = new Vector2(1600f, 240f);
            titleGroup = title.GetComponent<CanvasGroup>();
            titleGroup.alpha = 0f;

            var lv = race.Level;
            string name = lv != null ? lv.displayName : "TRACK";
            if (name.StartsWith("Touge - ")) name = name.Substring(8);
            float km = path.Length / 1000f;
            int rivals = 0;
            foreach (var ai in FindObjectsByType<AIRacer>(FindObjectsSortMode.None)) if (ai.isActiveAndEnabled) rivals++;
            string rivalsText = rivals == 0 ? "TIME TRIAL" : rivals == 1 ? "1 RIVAL" : $"{rivals} RIVALS";
            string info = race.PointToPoint
                ? $"SPRINT  <color=#FFC83D>//</color>  {km:0.00} KM  <color=#FFC83D>//</color>  {rivalsText}"
                : $"LAP {km:0.00} KM  <color=#FFC83D>//</color>  {race.Laps} LAP{(race.Laps == 1 ? "" : "S")}  <color=#FFC83D>//</color>  {km * race.Laps:0.00} KM TOTAL  <color=#FFC83D>//</color>  {rivalsText}";

            Text(tr, "Name", name.ToUpperInvariant(), 92, new Vector2(0f, 90f), new Color(1f, 0.85f, 0.25f), font);
            Text(tr, "Info", info, 34, new Vector2(0f, 30f), Color.white, font);
            Text(tr, "Skip", "ENTER / SPACE  TO SKIP", 20, new Vector2(0f, -10f), new Color(1f, 1f, 1f, 0.55f), font);
        }

        static RectTransform Bar(Transform parent, string name, float y)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, y); rt.anchorMax = new Vector2(1f, y);
            rt.pivot = new Vector2(0.5f, y);
            rt.sizeDelta = new Vector2(0f, 0f);
            go.GetComponent<Image>().color = Color.black;
            return rt;
        }

        static void Text(RectTransform parent, string name, string text, float size, Vector2 pos, Color color, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text; t.fontSize = size; t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(1600f, size * 1.3f);
        }
    }
}
