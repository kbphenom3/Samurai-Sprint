using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Racing
{
    /// <summary>
    /// Samurai Sprint OST player (Resources/Music, follows the Music volume slider).
    ///
    /// The tracks are finished songs, not stems, so the adaptive scoring is done with what a single
    /// stereo track allows – timing, filtering and level:
    ///  • Flyover: the track's own intro plays under a low-pass filter (muffled, "from outside").
    ///  • Countdown: it cross-fades to the bar before the song's drop, timed so the drop lands
    ///    exactly on GO, while the filter opens up through 3-2-1.
    ///  • GO: filter fully open, full level – the drop and the launch hit together.
    ///  • Final lap / last 15% of a sprint: the mix pushes louder; leading it stays there, chasing
    ///    pushes a touch more.
    ///  • Pause: muffled and quieter instead of silent.
    ///  • Win: quick fade. Loss / time-up / off the mountain: the filter sweeps shut while it fades
    ///    (a "power-down").
    /// Menus play the menu playlist (carries on between the menu and results screens); the garage
    /// has its own track.
    /// </summary>
    public class MusicManager : MonoBehaviour
    {
        struct Song
        {
            public string file; public float drop;
            public Song(string f, float d) { file = f; drop = d; }
        }

        // drop = where the bass/drums come in (seconds), measured from the files
        static readonly Song Harbor = new Song("race_1", 25.75f);
        static readonly Song Canyon = new Song("race_2", 25.3f);
        static readonly Song Midnight = new Song("race_3", 40.6f);
        static readonly Song Pass = new Song("apostasy", 15.25f);
        static readonly Song Garage = new Song("garage_1", 28.45f);
        static readonly string[] MenuList = { "menu_1", "menu_2" };

        const float BaseLevel = 0.62f;     // music under the engines and effects
        const float RaceBoost = 1.5f;      // in a race the music has to sit over the engines, not under them

        static MusicManager instance;
        AudioSource a, b;                  // two decks for cross-fades
        AudioLowPassFilter fa, fb;
        AudioSource cur;
        float cutoff = 22000f, level = 1f, targetCutoff = 22000f, targetLevel = 1f;
        float cutoffSpeed = 4f, levelSpeed = 2f;
        int menuIndex = -1;
        bool inMenus;
        Coroutine raceRoutine, fadeRoutine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("MusicManager");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MusicManager>();
        }

        void Awake()
        {
            a = Deck("DeckA", out fa);
            b = Deck("DeckB", out fb);
            cur = a;
            menuIndex = Random.Range(0, MenuList.Length);
            SceneManager.sceneLoaded += OnScene;
        }

        void OnDestroy() => SceneManager.sceneLoaded -= OnScene;

        AudioSource Deck(string name, out AudioLowPassFilter f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.ignoreListenerPause = true;   // keeps playing (muffled) on the pause menu
            s.priority = 0;
            f = go.AddComponent<AudioLowPassFilter>();
            f.cutoffFrequency = 22000f;
            return s;
        }

        static float Slider => SaveSystem.Settings != null ? SaveSystem.Settings.musicVolume : 0.8f;

        // ------------------------------------------------------------------ scenes

        void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            if (raceRoutine != null) { StopCoroutine(raceRoutine); raceRoutine = null; }
            string n = scene.name;

            if (n == "Boot") { FadeOutAll(0.3f); inMenus = false; return; }

            if (n == "Results") { EnsureMenu(); Open(); return; }

            if (n == "MainMenu") { EnsureMenu(); Open(); return; }

            // a race scene
            inMenus = false;
            raceRoutine = StartCoroutine(RaceScore());
        }

        bool inGarage;

        /// <summary>The garage has its own track (Garage 1): it starts on its drop, and the menu
        /// playlist picks up again when you leave.</summary>
        public static void EnterGarage()
        {
            if (instance == null) return;
            instance.garagePanels++;
            instance.leaveTimer = -1f;   // switching garage tabs: stay on the garage track
            if (instance.inGarage) return;
            instance.inGarage = true;
            instance.inMenus = false;
            instance.PlayNew(Garage.file, Mathf.Max(0f, Garage.drop - 2f), 0.8f, loop: true);
            instance.Open();
        }

        public static void LeaveGarage()
        {
            if (instance == null) return;
            instance.garagePanels = Mathf.Max(0, instance.garagePanels - 1);
            // a tab switch opens the new tab before closing the old one: only leave when none is open
            if (!instance.inGarage || instance.garagePanels > 0) return;
            instance.leaveTimer = 0.15f;   // confirmed in Update unless another garage tab opens
        }

        float leaveTimer = -1f;
        int garagePanels;   // garage / paint panels currently open

        void EnsureMenu()
        {
            inGarage = false;
            if (inMenus && cur.isPlaying) return;   // keep the menu song going (menu <-> results)
            inMenus = true;
            NextMenuSong(1.2f);
        }

        void NextMenuSong(float fade)
        {
            menuIndex = (menuIndex + 1) % MenuList.Length;
            PlayNew(MenuList[menuIndex], 0f, fade, loop: false);
        }

        void Open() { targetCutoff = 22000f; targetLevel = 1f; cutoffSpeed = 3f; levelSpeed = 1.5f; }

        // ------------------------------------------------------------------ race

        IEnumerator RaceScore()
        {
            RaceController race = null;
            for (int i = 0; i < 30 && (race = RaceController.Current) == null; i++) yield return null;
            if (race == null || race.Level == null) { EnsureMenu(); yield break; }

            Song song = SongFor(race.Level.trackId);

            if (GameManager.Instance.ReplayMode)
            {
                // replay: straight in at the drop, open
                PlayNew(song.file, Mathf.Max(0f, song.drop - 0.5f), 0.4f, loop: true);
                cutoff = targetCutoff = 22000f; level = targetLevel = 1f;
                ApplyFilter();
                yield break;
            }

            // flyover: the intro, muffled
            PlayNew(song.file, 0f, 0.8f, loop: true);
            cutoff = targetCutoff = 700f; level = targetLevel = 0.75f;
            ApplyFilter();

            // wait for the lights
            while (race != null && race.State == RaceState.Countdown && race.CountdownRemaining <= 0f) yield return null;
            if (race == null) yield break;

            // jump to just before the drop so it lands on GO
            float remaining = race.CountdownRemaining;
            if (race.State == RaceState.Countdown && remaining > 0.2f)
            {
                float start = Mathf.Max(0f, song.drop - remaining - 0.15f);   // a hair early: the cross-fade
                PlayNew(song.file, start, 0.15f, loop: true);
                targetCutoff = 900f; cutoffSpeed = 6f;
                while (race != null && race.State == RaceState.Countdown)
                {
                    float r = race.CountdownRemaining;
                    // 3-2-1: the filter opens in steps with the lights
                    targetCutoff = r > 2f ? 1100f : r > 1f ? 2200f : 4500f;
                    targetLevel = Mathf.Lerp(1f, 0.8f, r / 3f);
                    yield return null;
                }
            }
            if (race == null) yield break;

            // GO: the drop
            cutoff = targetCutoff = 22000f; cutoffSpeed = 20f;
            level = 1.05f; targetLevel = 1f; levelSpeed = 0.6f;

            bool finalShown = false;
            while (race != null)
            {
                switch (race.State)
                {
                    case RaceState.Paused:
                        targetCutoff = 650f; targetLevel = 0.55f; cutoffSpeed = 8f; levelSpeed = 4f;
                        break;
                    case RaceState.Racing:
                        bool final = race.FinalStretch;
                        bool leading = race.PlayerPosition == 1;
                        targetCutoff = 22000f; cutoffSpeed = 8f; levelSpeed = 0.8f;
                        targetLevel = final ? (leading ? 1.12f : 1.18f) : 1f;
                        if (final && !finalShown) { finalShown = true; level = Mathf.Max(level, 1.1f); }
                        break;
                    case RaceState.Finished:
                        bool won = race.PlayerPosition == 1;
                        if (won) { targetLevel = 0f; levelSpeed = 0.9f; }
                        else { targetCutoff = 400f; cutoffSpeed = 1.2f; targetLevel = 0f; levelSpeed = 0.6f; }
                        yield break;
                    case RaceState.Failed:
                        targetCutoff = 220f; cutoffSpeed = 1.6f; targetLevel = 0f; levelSpeed = 0.55f;   // power-down
                        yield break;
                }
                yield return null;
            }
        }

        static Song SongFor(string trackId)
        {
            switch (trackId)
            {
                case "track1": return Harbor;
                case "track2": return Canyon;
                case "track3": return Midnight;
                case "touge_apostasy": return Pass;
                default: return Harbor;
            }
        }

        // ------------------------------------------------------------------ decks

        void PlayNew(string file, float startAt, float fade, bool loop)
        {
            var clip = Resources.Load<AudioClip>("Music/" + file);
            if (clip == null) { Debug.LogWarning("[Music] missing Resources/Music/" + file); return; }
            var next = cur == a ? b : a;
            var old = cur;
            next.clip = clip;
            next.loop = loop;
            next.time = Mathf.Clamp(startAt, 0f, Mathf.Max(0f, clip.length - 1f));
            next.volume = 0f;
            next.Play();
            cur = next;
            if (fadeRoutine != null) StopCoroutine(fadeRoutine);   // a newer cue wins over a fade in progress
            fadeRoutine = StartCoroutine(Crossfade(old, next, fade));
        }

        float deckA = 0f, deckB = 0f;   // cross-fade weights

        IEnumerator Crossfade(AudioSource from, AudioSource to, float seconds)
        {
            float t = 0f;
            float fromStart = from == a ? deckA : deckB;
            while (t < seconds)
            {
                t += Time.unscaledDeltaTime;
                float k = seconds <= 0f ? 1f : Mathf.Clamp01(t / seconds);
                SetWeight(to, k);
                SetWeight(from, fromStart * (1f - k));
                yield return null;
            }
            SetWeight(to, 1f);
            SetWeight(from, 0f);
            if (from != to) from.Stop();
        }

        void SetWeight(AudioSource s, float w) { if (s == a) deckA = w; else deckB = w; }

        void FadeOutAll(float seconds) { targetLevel = 0f; levelSpeed = 1f / Mathf.Max(0.05f, seconds); }

        void ApplyFilter() { fa.cutoffFrequency = cutoff; fb.cutoffFrequency = cutoff; }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            // cutoff moves in log space so the sweeps sound even
            float lc = Mathf.Log(cutoff), lt = Mathf.Log(targetCutoff);
            cutoff = Mathf.Exp(Mathf.MoveTowards(lc, lt, cutoffSpeed * dt));
            level = Mathf.MoveTowards(level, targetLevel, levelSpeed * dt);
            ApplyFilter();

            float v = Mathf.Min(1f, BaseLevel * Slider * level * (RaceController.Current != null ? RaceBoost : 1f));
            a.volume = v * deckA;
            b.volume = v * deckB;

            if (leaveTimer >= 0f && (leaveTimer -= dt) < 0f && inGarage)
            {
                inGarage = false;
                if (SceneManager.GetActiveScene().name == "MainMenu") { inMenus = true; NextMenuSong(0.8f); }
            }

            // menu playlist: next song when this one ends
            if (inMenus && cur.clip != null && !cur.loop && !cur.isPlaying) NextMenuSong(0.5f);
        }
    }
}
