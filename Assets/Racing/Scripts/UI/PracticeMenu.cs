using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace Racing
{
    /// <summary>Practice setup: pick any track, 1-9 laps and 0-3 rivals, then race (half credits, no championship).</summary>
    public class PracticeMenu : MonoBehaviour
    {
        [SerializeField] TMP_Text trackText;
        [SerializeField] TMP_Text lapsText;
        [SerializeField] TMP_Text rivalsText;
        [SerializeField] TMP_Text difficultyText;
        [SerializeField] TMP_Text catchUpText;

        int track, laps = 2, rivals = 1;

        void OnEnable() => Refresh();

        int TrackCount => GameManager.Instance.PracticeTracks.Count;

        public void ChangeTrack(int delta)
        {
            int n = Mathf.Max(1, TrackCount);
            track = (track + delta + n) % n;
            var lv = GameManager.Instance.PracticeTracks[track];
            if (lv != null) laps = lv.laps;
            Refresh();
        }

        public void ChangeLaps(int delta) { if (CurrentIsSprint) return; laps = Mathf.Clamp(laps + delta, 1, 9); Refresh(); }
        public void ChangeRivals(int delta) { rivals = Mathf.Clamp(rivals + delta, 0, 3); Refresh(); }

        /// <summary>Rival skill, set before the race (not from the pause menu). Saved with the settings.</summary>
        public void ChangeDifficulty(int delta)
        {
            var s = SaveSystem.Settings;
            s.aiDifficulty = (s.aiDifficulty + delta + AIDifficulty.Count) % AIDifficulty.Count;
            SaveSystem.SaveSettings();
            Refresh();
        }

        public void ChangeCatchUp(int delta)
        {
            var s = SaveSystem.Settings;
            int n = AIDifficulty.CatchUpNames.Length;
            s.catchUp = (s.catchUp + delta + n) % n;
            SaveSystem.SaveSettings();
            Refresh();
        }

        public void StartPractice() => GameManager.Instance.StartPractice(track, laps, rivals);

        bool CurrentIsSprint
        {
            get
            {
                var list = GameManager.Instance.PracticeTracks;
                return track < list.Count && GameManager.Instance.IsSprint(list[track]);
            }
        }

        void Refresh()
        {
            var list = GameManager.Instance.PracticeTracks;
            if (track >= list.Count) track = 0;
            string name = track < list.Count && list[track] != null ? list[track].displayName : "-";
            int dash = name.IndexOf(" - ");
            if (dash >= 0) name = name.Substring(dash + 3);   // "Track 2 - Canyon Twist" -> "Canyon Twist"
            if (trackText != null) trackText.text = name;
            bool sprint = CurrentIsSprint;
            if (lapsText != null)
            {
                lapsText.text = sprint ? "SPRINT - A TO B" : laps == 1 ? "1 LAP" : $"{laps} LAPS";
                lapsText.color = sprint ? new Color(0.6f, 0.6f, 0.65f) : Color.white;
                foreach (var b in lapsText.transform.parent.GetComponentsInChildren<Button>(true))
                {
                    b.interactable = !sprint;
                    if (!b.TryGetComponent(out CanvasGroup g)) g = b.gameObject.AddComponent<CanvasGroup>();
                    g.alpha = sprint ? 0.25f : 1f;
                }
            }
            if (rivalsText != null) rivalsText.text = rivals == 0 ? "SOLO" : rivals == 1 ? "1 RIVAL" : $"{rivals} RIVALS";
            var st = SaveSystem.Settings;
            var d = AIDifficulty.Get(st.aiDifficulty);
            if (difficultyText != null) difficultyText.text = $"{d.name}  <size=70%><color=#7CFF9A>x{d.creditMultiplier:0.##} WIN CR</color></size>";
            if (catchUpText != null) catchUpText.text = AIDifficulty.CatchUpNames[Mathf.Clamp(st.catchUp, 0, AIDifficulty.CatchUpNames.Length - 1)];
        }
    }
}
