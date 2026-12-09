using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>
    /// Loading screen shown between scenes: track name, the full controls map (keyboard + gamepad),
    /// a random tip and a progress bar. Loads asynchronously and stays up for a short minimum time so
    /// the tip can be read. Lives in Resources/LoadingScreen.prefab; SceneLoader uses it when present.
    /// </summary>
    public class LoadingScreen : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text subtitleText;
        [SerializeField] TMP_Text tipText;
        [SerializeField] Image progressFill;
        [SerializeField] RectTransform spinner;
        [SerializeField] float minimumSeconds = 2.2f;

        static readonly string[] Tips =
        {
            "Hold the throttle on the grid: the launch limiter parks the needle in the green. Be on it at GO for a PERFECT LAUNCH (+150).",
            "NOS refills slowly while you drive and tops up a third of the bottle every lap. Save it for the straights.",
            "Bigger turbos hit harder but spool later. Keep the revs up through corners to stay on boost.",
            "Tap the handbrake (Space / A) to swing the rear around a hairpin, then get straight back on the throttle.",
            "Glancing a wall keeps most of your speed. Hitting it head-on doesn't.",
            "Finish a race without touching a wall to unlock the stage-4 Coilover Race Kit.",
            "Every part can be downgraded for free in the Garage: try the car without NOS or with a smaller turbo.",
            "Stage-4 parts need an achievement. Check the Garage to see what each one asks for.",
            "Practice mode: any track, any laps, 0-3 rivals. Half credits, and your best laps still count.",
            "Beat your ghost: the white car replays your best lap on every track.",
            "Brake upgrades let you brake later and carry more speed into the corner.",
            "Press C to switch cameras: chase, far chase, hood or bumper.",
            "Missed a checkpoint? Press R (or Y) to get back on track at the last one.",
            "Checkpoints add time. Laps add more. Run out and the race is over.",
            "Better tires carve through corners; stiffer suspension stops the car swapping ends.",
            "Win Midnight Run in 1st to unlock the Straight-Cut Race Box and its gear whine.",
            "Win all three championship races in one run to unlock the Touge Showdown down the Pass of Apostasy.",
            "Touge: brake before the hairpin, not in it. The guardrail won't forgive you.",
        };

        static LoadingScreen active;

        public static bool TryLoad(string sceneName)
        {
            if (active != null) return true;
            var prefab = Resources.Load<LoadingScreen>("LoadingScreen");
            if (prefab == null) return false;
            active = Instantiate(prefab);
            DontDestroyOnLoad(active.gameObject);
            active.StartCoroutine(active.Run(sceneName));
            return true;
        }

        IEnumerator Run(string sceneName)
        {
            Set(titleText, TitleFor(sceneName, out string sub));
            Set(subtitleText, sub);
            Set(tipText, Tips[Random.Range(0, Tips.Length)]);
            if (progressFill != null) progressFill.fillAmount = 0f;

            yield return Fade(0f, 1f, 0.25f);
            AudioListener.pause = false;

            float start = Time.unscaledTime;
            float minTime = sceneName.StartsWith("Track") ? minimumSeconds : 0.9f;   // tips matter before a race
            var op = SceneManager.LoadSceneAsync(sceneName);
            op.allowSceneActivation = false;
            float shown = 0f;
            while (op.progress < 0.9f || Time.unscaledTime - start < minTime)
            {
                float target = Mathf.Min(op.progress / 0.9f, (Time.unscaledTime - start) / minTime);
                shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime * 1.5f);
                if (progressFill != null) progressFill.fillAmount = shown;
                yield return null;
            }
            if (progressFill != null) progressFill.fillAmount = 1f;
            op.allowSceneActivation = true;
            while (!op.isDone) yield return null;
            yield return null;
            yield return Fade(1f, 0f, 0.35f);
            active = null;
            Destroy(gameObject);
        }

        void Update()
        {
            if (spinner != null) spinner.Rotate(0f, 0f, -240f * Time.unscaledDeltaTime);
        }

        IEnumerator Fade(float a, float b, float time)
        {
            float t = 0f;
            while (t < time)
            {
                t += Time.unscaledDeltaTime;
                if (group != null) group.alpha = Mathf.Lerp(a, b, t / time);
                yield return null;
            }
            if (group != null) group.alpha = b;
        }

        static string TitleFor(string scene, out string subtitle)
        {
            subtitle = "";
            var gm = GameManager.Instance;
            foreach (var lv in gm.AllTracks)
            {
                if (lv == null || lv.sceneName != scene) continue;
                string name = lv.displayName;
                int dash = name.IndexOf(" - ");
                if (dash >= 0) name = name.Substring(dash + 3);
                int laps = gm.LapsFor(lv);
                bool touge = gm.Touge == lv && !gm.IsPractice;
                subtitle = touge ? "TOUGE SHOWDOWN  -  DOWNHILL SPRINT  -  ONE RUN, NO SECOND CHANCES" : gm.IsPractice ? $"PRACTICE  -  {laps} LAP{(laps == 1 ? "" : "S")}  -  {gm.PracticeRivals} RIVAL{(gm.PracticeRivals == 1 ? "" : "S")}"
                                         : $"RACE {gm.CurrentLevelIndex + 1} OF {gm.Championship.Count}  -  {laps} LAPS";
                return name;
            }
            if (scene == "Results") return "RESULTS";
            return "SAMURAI SPRINT";
        }

        static void Set(TMP_Text t, string s)
        {
            if (t != null) t.text = s;
        }
    }
}
