using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>
    /// Cinematic start-up for the main menu (midnight car park):
    ///   black → ignition sound → headlights flicker on → camera glides low around the car →
    ///   katana-slash wipe + flash + bass hit → SAMURAI SPRINT slams in → menu slides in.
    /// Any key / click / gamepad button skips. The full version plays once per session; coming back
    /// from a race gets a short fade-in instead. Afterwards the camera keeps a slow cinematic drift.
    /// </summary>
    public class MenuIntro : MonoBehaviour
    {
        [Header("Scene")]
        [SerializeField] Transform cameraRig;
        [SerializeField] Transform car;
        [SerializeField] Light[] headlights;
        [SerializeField] Turntable turntable;
        [SerializeField] AudioSource ambience;

        [Header("UI")]
        [SerializeField] Image fade;              // full-screen black/white
        [SerializeField] RectTransform slash;     // thin bright bar that wipes across
        [SerializeField] TMP_Text bigTitle;
        [SerializeField] TMP_Text bigSubtitle;
        [SerializeField] RectTransform menuPanel;
        [SerializeField] CanvasGroup menuGroup;

        [Header("Camera path (world space, car at the origin)")]
        [SerializeField] Vector3[] path =
        {
            new Vector3(4.2f, 0.45f, 7.2f), new Vector3(-4.2f, 0.65f, 5.6f),
            new Vector3(-4.8f, 1.1f, -2.2f), new Vector3(3.2f, 1.6f, -6.2f)
        };
        [SerializeField] Vector3 finalLook = new Vector3(1.4f, 0.6f, 0f);
        [SerializeField] float flyTime = 3.4f;

        /// <summary>Garage / paint shop open: frame the car on the right, clear of the menus.</summary>
        public static bool Showroom;

        static bool playedThisSession;
        bool skip;
        Vector2 panelHome;
        float baseLightIntensity = 1f;
        bool idle;
        Vector3 idlePos;

        void Start()
        {
            panelHome = menuPanel != null ? menuPanel.anchoredPosition : Vector2.zero;
            if (headlights != null && headlights.Length > 0 && headlights[0] != null) baseLightIntensity = headlights[0].intensity;
            StartCoroutine(playedThisSession ? Short() : Full());
            playedThisSession = true;
        }

        static float MusicLevel => 0.1f * SaveSystem.Settings.musicVolume;   // just the rain/city bed now: the OST carries the menu

        void Update()
        {
            if (idle && ambience != null) ambience.volume = MusicLevel;   // follows the Music slider live
            if (!skip && !idle && AnyInput()) skip = true;
            if (idle && cameraRig != null && Showroom)
            {
                ShowroomPose(out Vector3 sp, out Quaternion sr);
                float k = 1f - Mathf.Exp(-4f * Time.deltaTime);
                cameraRig.position = Vector3.Lerp(cameraRig.position, sp, k);
                cameraRig.rotation = Quaternion.Slerp(cameraRig.rotation, sr, k);
            }
            else if (idle && cameraRig != null)
            {
                // slow drift: breathe in and out, a touch of orbit
                float t = Time.time;
                Vector3 drift = new Vector3(Mathf.Sin(t * 0.13f) * 0.35f, Mathf.Sin(t * 0.21f) * 0.08f, Mathf.Cos(t * 0.11f) * 0.25f);
                cameraRig.position = Vector3.Lerp(cameraRig.position, idlePos + drift, Time.deltaTime * 2f);
                cameraRig.rotation = Quaternion.Slerp(cameraRig.rotation, Quaternion.LookRotation(finalLook - cameraRig.position), Time.deltaTime * 3f);
            }
        }

        /// <summary>
        /// Camera pose that puts the car (at the origin) at ~83% across the screen and a little
        /// below centre, 8.5 m away, looking slightly down from the front-left quarter.
        /// </summary>
        void ShowroomPose(out Vector3 pos, out Quaternion rot)
        {
            var cam = cameraRig.GetComponentInChildren<Camera>();
            float vfov = (cam != null ? cam.fieldOfView : 60f) * Mathf.Deg2Rad;
            float aspect = cam != null ? cam.aspect : 16f / 9f;
            float tanV = Mathf.Tan(vfov * 0.5f), tanH = tanV * aspect;
            const float depth = 9.2f, ndcX = 0.57f, ndcY = -0.06f;
            rot = Quaternion.LookRotation(new Vector3(0.45f, -0.2f, 1f).normalized, Vector3.up);
            Vector3 carCentre = new Vector3(0f, 0.6f, 0f);
            pos = carCentre - rot * new Vector3(ndcX * depth * tanH, ndcY * depth * tanV, depth);
        }

        static bool AnyInput()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame) return true;
            var m = Mouse.current;
            if (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame)) return true;
            var pad = Gamepad.current;
            return pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame);
        }

        // ------------------------------------------------------------------ sequences

        IEnumerator Full()
        {
            SetMenu(0f, -700f);
            SetFade(Color.black, 1f);
            SetTitle(0f, 1f);
            if (slash != null) slash.gameObject.SetActive(false);
            SetLights(0f);
            if (turntable != null) turntable.enabled = false;
            if (ambience != null) ambience.volume = 0f;
            PlaceCamera(0f);

            yield return Wait(0.5f);
            if (!skip) Sfx.Play("engine_start", 0.9f);
            yield return Wait(0.7f);

            // headlights flicker on
            float[] pattern = { 0.6f, 0f, 1f, 0.2f, 1f };
            foreach (float p in pattern)
            {
                if (skip) break;
                SetLights(p);
                yield return Wait(0.07f);
            }
            SetLights(1f);

            // fade up while the camera starts gliding
            float t = 0f;
            while (t < flyTime && !skip)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / flyTime);
                PlaceCamera(u);
                SetFade(Color.black, 1f - Mathf.Clamp01(t / 0.9f));
                if (ambience != null) ambience.volume = Mathf.Lerp(0f, MusicLevel, u);
                if (t > flyTime - 0.45f && slash != null && !slash.gameObject.activeSelf) StartCoroutine(Slash());
                yield return null;
            }

            if (!skip)
            {
                // title slam
                Sfx.Play("intro_hit", 1f);
                SetFade(Color.white, 0.85f);
                float k = 0f;
                while (k < 0.55f && !skip)
                {
                    k += Time.deltaTime;
                    float v = Mathf.Clamp01(k / 0.55f);
                    SetFade(Color.white, 0.85f * (1f - v));
                    SetTitle(Mathf.Clamp01(v * 3f), Mathf.Lerp(1.7f, 1f, 1f - Mathf.Pow(1f - v, 3f)));
                    if (cameraRig != null) cameraRig.position += Random.insideUnitSphere * 0.03f * (1f - v);
                    yield return null;
                }
                SetTitle(1f, 1f);
                yield return Wait(1.1f);
            }

            yield return Finish();
        }

        IEnumerator Short()
        {
            SetMenu(0f, -700f);
            SetTitle(0f, 1f);
            if (slash != null) slash.gameObject.SetActive(false);
            SetLights(1f);
            PlaceCamera(1f);
            SetFade(Color.black, 1f);
            float t = 0f;
            while (t < 0.5f)
            {
                t += Time.deltaTime;
                SetFade(Color.black, 1f - t / 0.5f);
                yield return null;
            }
            yield return Finish();
        }

        IEnumerator Finish()
        {
            SetLights(1f);
            PlaceCamera(1f);
            SetFade(Color.black, 0f);
            if (slash != null) slash.gameObject.SetActive(false);
            if (turntable != null) turntable.enabled = true;
            if (ambience != null) ambience.volume = MusicLevel;
            idlePos = cameraRig != null ? cameraRig.position : Vector3.zero;
            idle = true;

            // big title drifts up and away while the menu slides in from the left
            float t = 0f;
            const float dur = 0.6f;
            float titleStart = bigTitle != null ? bigTitle.alpha : 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float v = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / dur), 3f);
                SetMenu(v, Mathf.Lerp(-700f, 0f, v));
                if (bigTitle != null)
                {
                    bigTitle.alpha = titleStart * (1f - v);
                    bigTitle.rectTransform.anchoredPosition = new Vector2(0f, 60f + 160f * v);
                }
                if (bigSubtitle != null) bigSubtitle.alpha = titleStart * (1f - v);
                yield return null;
            }
            SetMenu(1f, 0f);
            SetTitle(0f, 1f);
        }

        IEnumerator Slash()
        {
            slash.gameObject.SetActive(true);
            Sfx.Play("whoosh", 0.9f);
            float w = ((RectTransform)slash.parent).rect.width + 600f;
            float t = 0f;
            while (t < 0.28f)
            {
                t += Time.deltaTime;
                float v = Mathf.Clamp01(t / 0.28f);
                slash.anchoredPosition = new Vector2(Mathf.Lerp(-w * 0.5f, w * 0.5f, v), 40f);
                yield return null;
            }
            slash.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ helpers

        IEnumerator Wait(float s)
        {
            float t = 0f;
            while (t < s && !skip) { t += Time.deltaTime; yield return null; }
        }

        void PlaceCamera(float u)
        {
            if (cameraRig == null || path == null || path.Length < 4) return;
            float e = u * u * (3f - 2f * u);   // ease in-out
            Vector3 p = Bezier(path[0], path[1], path[2], path[3], e);
            Vector3 look = Vector3.Lerp(new Vector3(0f, 0.55f, 0.6f), finalLook, e);
            cameraRig.position = p;
            cameraRig.rotation = Quaternion.LookRotation(look - p);
        }

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float s = 1f - t;
            return s * s * s * a + 3f * s * s * t * b + 3f * s * t * t * c + t * t * t * d;
        }

        void SetLights(float k)
        {
            if (headlights == null) return;
            foreach (var l in headlights) if (l != null) l.intensity = baseLightIntensity * k;
        }

        void SetFade(Color c, float a)
        {
            if (fade == null) return;
            c.a = a;
            fade.color = c;
            fade.raycastTarget = a > 0.05f;
        }

        void SetTitle(float alpha, float scale)
        {
            if (bigTitle != null) { bigTitle.alpha = alpha; bigTitle.rectTransform.localScale = Vector3.one * scale; bigTitle.rectTransform.anchoredPosition = new Vector2(0f, 60f); }
            if (bigSubtitle != null) bigSubtitle.alpha = alpha;
        }

        void SetMenu(float alpha, float x)
        {
            if (menuGroup != null) { menuGroup.alpha = alpha; menuGroup.interactable = alpha > 0.9f; menuGroup.blocksRaycasts = alpha > 0.9f; }
            if (menuPanel != null) menuPanel.anchoredPosition = panelHome + new Vector2(x, 0f);
        }
    }
}
