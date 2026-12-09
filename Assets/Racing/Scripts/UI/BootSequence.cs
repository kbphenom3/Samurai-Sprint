using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>
    /// First scene: the "KBphenom Productions" logo reveal, then a driving-safety notice, then a
    /// fade into the main menu (which is loaded in the background meanwhile). Any key skips a card.
    /// </summary>
    public class BootSequence : MonoBehaviour
    {
        [SerializeField] CanvasGroup logoGroup;
        [SerializeField] RectTransform logoRoot;
        [SerializeField] RectTransform sweep;          // light bar that passes over the logo
        [SerializeField] Image underline;
        [SerializeField] CanvasGroup safetyGroup;
        [SerializeField] Image fade;
        [SerializeField] string nextScene = "MainMenu";
        [SerializeField] float safetySeconds = 6f;

        bool skip;
        AsyncOperation load;

        IEnumerator Start()
        {
            Time.timeScale = 1f;
            _ = GameManager.Instance;   // load the save + apply the audio settings first
#if UNITY_WEBGL
            // the public (anonymous) showcase build: the game's own name instead of the studio name
            if (logoRoot != null)
            {
                var n = logoRoot.Find("Name")?.GetComponent<TMPro.TMP_Text>();
                var p = logoRoot.Find("Productions")?.GetComponent<TMPro.TMP_Text>();
                if (n != null) n.text = "SAMURAI SPRINT";
                if (p != null) p.text = "A  C S  4 5 8  P R O J E C T";
            }
#endif
            Set(logoGroup, 0f); Set(safetyGroup, 0f);
            SetFade(1f);
            if (underline != null) underline.fillAmount = 0f;

            yield return Wait(0.4f, false);
            SetFade(0f);

            // ---- logo
            Sfx.Play("logo_sting", 1f);
            float t = 0f;
            while (t < 1.2f && !skip)
            {
                t += Time.deltaTime;
                float v = Mathf.Clamp01(t / 1.2f);
                float e = 1f - Mathf.Pow(1f - v, 3f);
                Set(logoGroup, Mathf.Clamp01(t / 0.5f));
                if (logoRoot != null) logoRoot.localScale = Vector3.one * Mathf.Lerp(1.12f, 1f, e);
                if (underline != null) underline.fillAmount = e;
                if (sweep != null) sweep.anchoredPosition = new Vector2(Mathf.Lerp(-900f, 900f, v), 0f);
                yield return null;
            }
            Set(logoGroup, 1f);
            if (logoRoot != null) logoRoot.localScale = Vector3.one;
            if (underline != null) underline.fillAmount = 1f;
            yield return Wait(1.6f, true);
            yield return FadeGroup(logoGroup, 1f, 0f, 0.5f);

            // ---- safety notice (the menu loads in the background while it's read; starting the load
            //      only now keeps the logo animation smooth)
            load = SceneManager.LoadSceneAsync(nextScene);
            if (load != null) load.allowSceneActivation = false;
            yield return FadeGroup(safetyGroup, 0f, 1f, 0.6f);
            yield return Wait(safetySeconds, true);
            yield return FadeGroup(safetyGroup, 1f, 0f, 0.5f);

            // ---- into the menu
            if (load != null)
            {
                while (load.progress < 0.9f) yield return null;
                load.allowSceneActivation = true;
            }
            else SceneManager.LoadScene(nextScene);
        }

        void Update()
        {
            var kb = Keyboard.current; var m = Mouse.current; var pad = Gamepad.current;
            if ((kb != null && kb.anyKey.wasPressedThisFrame) || (m != null && m.leftButton.wasPressedThisFrame) ||
                (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)))
                skip = true;
        }

        IEnumerator Wait(float seconds, bool skippable)
        {
            skip = false;
            float t = 0f;
            while (t < seconds && !(skippable && skip)) { t += Time.deltaTime; yield return null; }
            skip = false;
        }

        IEnumerator FadeGroup(CanvasGroup g, float a, float b, float time)
        {
            float t = 0f;
            while (t < time) { t += Time.deltaTime; Set(g, Mathf.Lerp(a, b, t / time)); yield return null; }
            Set(g, b);
        }

        static void Set(CanvasGroup g, float a) { if (g != null) g.alpha = a; }

        void SetFade(float a)
        {
            if (fade == null) return;
            var c = fade.color; c.a = a; fade.color = c;
        }
    }
}
