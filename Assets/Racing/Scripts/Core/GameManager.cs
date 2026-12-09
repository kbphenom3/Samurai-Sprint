using System;
using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Survives scene loads (DontDestroyOnLoad) and carries championship points and race
    /// results from track to track and into the Results scene.
    /// Access it through GameManager.Instance: if none exists yet (e.g. you pressed Play
    /// in a track scene), it is created from Resources/GameManager.prefab.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        static GameManager instance;

        public static GameManager Instance
        {
            get
            {
                if (instance == null)
                {
                    var prefab = Resources.Load<GameManager>("GameManager");
                    if (prefab != null) Instantiate(prefab);   // Awake assigns instance
                    else new GameObject("GameManager").AddComponent<GameManager>();
                }
                return instance;
            }
        }

        [Tooltip("Tracks in championship order.")]
        [SerializeField] LevelConfig[] championship = Array.Empty<LevelConfig>();
        [Tooltip("The special downhill sprint, unlocked by winning the championship.")]
        [SerializeField] LevelConfig touge;
        [SerializeField] string mainMenuScene = "MainMenu";
        [SerializeField] string resultsScene = "Results";

        readonly List<RaceResult> results = new List<RaceResult>();

        public IReadOnlyList<LevelConfig> Championship => championship;
        public IReadOnlyList<RaceResult> Results => results;
        public int ChampionshipPoints { get; private set; }
        public int CurrentLevelIndex { get; private set; } = -1;
        public RaceResult LastResult { get; private set; }
        public bool RunOver { get; private set; }
        public bool NewChampionshipRecord { get; private set; }

        // ---- practice mode: any track, any laps, any number of rivals; nothing championship-related
        public bool IsPractice { get; private set; }
        public int PracticeLaps { get; private set; } = 2;
        public int PracticeRivals { get; private set; }

        public int LapsFor(LevelConfig level) => IsPractice && !IsSprint(level) ? PracticeLaps : (IsSprint(level) ? 1 : level.laps);
        /// <summary>Point-to-point tracks (the touge) are a single run – no lap count to choose.</summary>
        public bool IsSprint(LevelConfig level) => level != null && (level.sprint || level == touge);
        public int RivalsFor(int championshipRivals) => IsPractice ? PracticeRivals : championshipRivals;

        LevelConfig currentConfig;
        public LevelConfig CurrentLevel => currentConfig;
        public LevelConfig Touge => touge;
        public bool IsTouge => touge != null && currentConfig == touge && !IsPractice;
        public bool TougeUnlocked => SaveSystem.Data.tougeUnlocked;

        /// <summary>Every track (championship + touge), e.g. for loading screens and records.</summary>
        public List<LevelConfig> AllTracks
        {
            get
            {
                var l = new List<LevelConfig>(championship);
                if (touge != null) l.Add(touge);
                return l;
            }
        }

        /// <summary>Tracks offered in practice: the touge joins once it's unlocked.</summary>
        public List<LevelConfig> PracticeTracks
        {
            get
            {
                var l = new List<LevelConfig>(championship);
                if (touge != null && TougeUnlocked) l.Add(touge);
                return l;
            }
        }

        public bool HasNextLevel =>
            !IsPractice && !IsTouge && !RunOver && CurrentLevelIndex >= 0 && CurrentLevelIndex < championship.Length - 1;

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);

            SaveSystem.Load();
            SettingsApplier.Apply(SaveSystem.Settings);
        }

        // ---------------- Flow ----------------

        /// <summary>Which car each rival drives: rolled for each new championship run / quick race,
        /// kept for retries and for the rest of a championship.</summary>
        public int RivalSeed { get; private set; } = Environment.TickCount;
        void RollRivals() => RivalSeed = Environment.TickCount ^ UnityEngine.Random.Range(1, int.MaxValue);

        public string RivalCar(int slot)
        {
            // a seeded shuffle of the garage, so rivals don't share a car (unless there are more rivals than cars)
            var ids = new System.Collections.Generic.List<string>(CarCatalog.Ids);
            var rng = new System.Random(RivalSeed);
            for (int i = ids.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (ids[i], ids[j]) = (ids[j], ids[i]); }
            return ids[Mathf.Abs(slot) % ids.Count];
        }

        public void StartPractice(int levelIndex, int laps, int rivals)
        {
            RollRivals();
            IsPractice = true;
            PracticeLaps = Mathf.Clamp(laps, 1, 9);
            PracticeRivals = Mathf.Clamp(rivals, 0, 3);
            ChampionshipPoints = 0;
            results.Clear();
            LastResult = null;
            RunOver = false;
            NewChampionshipRecord = false;
            var tracks = PracticeTracks;
            if (levelIndex >= 0 && levelIndex < tracks.Count) LoadConfig(tracks[levelIndex]);
        }

        public void StartTouge()
        {
            if (touge == null || !TougeUnlocked) return;
            RollRivals();
            IsPractice = false;
            ChampionshipPoints = 0;
            results.Clear();
            LastResult = null;
            RunOver = false;
            NewChampionshipRecord = false;
            LoadConfig(touge);
        }

        public void StartChampionship()
        {
            RollRivals();
            IsPractice = false;
            ChampionshipPoints = 0;
            results.Clear();
            LastResult = null;
            RunOver = false;
            NewChampionshipRecord = false;
            LoadLevel(0);
        }

        void LoadLevel(int index)
        {
            if (championship == null || index < 0 || index >= championship.Length || championship[index] == null)
            {
                Debug.LogError($"[GameManager] No level at index {index}. Fill the Championship list on the GameManager prefab.");
                return;
            }
            LoadConfig(championship[index]);
        }

        void LoadConfig(LevelConfig level)
        {
            if (level == null) return;
            currentConfig = level;
            CurrentLevelIndex = Array.IndexOf(championship, level);
            SceneLoader.Load(level.sceneName);
        }

        /// <summary>Called by RaceController when a track scene starts, so Play-from-track works in the editor.</summary>
        public void NotifyLevelLoaded(LevelConfig level)
        {
            currentConfig = level;
            CurrentLevelIndex = Array.IndexOf(championship, level);
        }

        /// <summary>Career stats behind the stage-4 unlocks; reports anything newly unlocked.</summary>
        void UpdateCareer(RaceResult r, bool lastTrack)
        {
            var d = SaveSystem.Data;
            int before = Upgrades.UnlockMask(d);

            if (r.perfectLaunch) d.perfectLaunches++;
            d.topSpeedKmh = Mathf.Max(d.topSpeedKmh, r.topSpeedKmh);
            // the 9,000-point engine unlock is for championship runs only (not practice or touge)
            if (!IsPractice && CurrentLevelIndex >= 0) d.bestRunPoints = Mathf.Max(d.bestRunPoints, ChampionshipPoints);
            if (r.finished)
            {
                // a practice win only counts against the full championship grid
                bool fullGrid = !IsPractice || PracticeRivals >= RivalsInChampionship(r.trackId);
                if (r.position == 1 && r.totalRacers > 1 && fullGrid && !d.wins.Contains(r.trackId)) d.wins.Add(r.trackId);
                if (r.wallHits == 0) d.cleanFinishes++;
                d.racesFinished++;
                if (lastTrack && CurrentLevelIndex >= 0) d.championshipsCompleted++;
            }

            // the Touge Showdown opens once all three championship races are won in one run
            // (a race without rivals counts as won by finishing it)
            if (lastTrack && !d.tougeUnlocked)
            {
                bool allWon = results.Count >= championship.Length;
                foreach (var res in results)
                    if (!res.finished || (res.totalRacers > 1 && res.position != 1)) allWon = false;
                if (allWon)
                {
                    d.tougeUnlocked = true;
                    r.newUnlocks.Add("TOUGE SHOWDOWN: THE PASS OF APOSTASY (main menu)");
                }
            }

            int gained = Upgrades.UnlockMask(d) & ~before;
            for (int i = 0; i < Upgrades.Count; i++)
                if ((gained & (1 << i)) != 0)
                    r.newUnlocks.Add($"{Upgrades.Names[i]} STAGE 4: {Upgrades.Stage4Names[i]}");
            r.unlockedRaceBox = (gained & (1 << (int)Part.Transmission)) != 0;
        }

        static int RivalsInChampionship(string trackId) => trackId == "track3" ? 3 : trackId == "track2" || trackId == "track4" || trackId == "touge_apostasy" ? 1 : 0;

        public void ReportRaceResult(RaceResult result)
        {
            result.newUnlocks.Clear();
            LastResult = result;
            results.Add(result);
            ChampionshipPoints += result.points;

            // garage credits: 1 per 10 points, saved straight away
            result.creditsEarned = Mathf.Max(0, result.points / (IsPractice ? 20 : 10));   // practice pays half
            if (IsTouge && result.finished && result.position == 1) result.creditsEarned += 500;   // showdown purse
            // beating harder rivals pays more: a win's credits scale with the rival skill setting
            bool beatRivals = result.finished && result.position == 1 && result.totalRacers > 1;
            result.difficultyBonus = 0;
            if (beatRivals)
            {
                float mult = AIDifficulty.Current.creditMultiplier;
                int bonus = Mathf.RoundToInt(result.creditsEarned * (mult - 1f));
                result.difficultyBonus = bonus;
                result.creditsEarned = Mathf.Max(0, result.creditsEarned + bonus);
            }
            SaveSystem.Data.credits += result.creditsEarned;

            bool lastTrack = CurrentLevelIndex >= championship.Length - 1;
            UpdateCareer(result, lastTrack && !IsPractice && !IsTouge && CurrentLevelIndex >= 0);
            SaveSystem.Save();
            if (IsPractice || IsTouge) RunOver = true;
            else if (!result.finished || lastTrack)
            {
                RunOver = true;
                NewChampionshipRecord = SaveSystem.SubmitChampionshipScore(ChampionshipPoints);
            }
            SceneLoader.Load(resultsScene);
        }

        /// <summary>True while a track is loaded to play back the last race.</summary>
        public bool ReplayMode { get; private set; }
        public bool CanReplay => ReplayData.Last != null && ReplayData.Last.Frames > 30 && CurrentLevel != null
                                 && ReplayData.Last.trackId == CurrentLevel.trackId;

        /// <summary>From the Results screen: reload the track and play the last race back.</summary>
        public void WatchReplay()
        {
            if (!CanReplay) { Sfx.Play("error"); return; }
            ReplayMode = true;
            LoadConfig(CurrentLevel);
        }

        public void EndReplay()
        {
            ReplayMode = false;
            SceneLoader.Load(resultsScene);
        }

        public void NextLevel()
        {
            if (HasNextLevel) LoadLevel(CurrentLevelIndex + 1);
        }

        /// <summary>From the Results screen: undo the last race's points and run that track again.</summary>
        public void RetryRace()
        {
            if (LastResult != null && results.Count > 0 && results[results.Count - 1] == LastResult)
            {
                ChampionshipPoints -= LastResult.points;
                results.RemoveAt(results.Count - 1);
            }
            LastResult = null;
            RunOver = false;
            NewChampionshipRecord = false;

            if (CurrentLevel != null) LoadConfig(CurrentLevel);
            else ReturnToMenu();
        }

        /// <summary>From the pause menu: restart the race in progress (nothing was recorded yet).</summary>
        public void RestartCurrentRace()
        {
            if (CurrentLevel != null) LoadConfig(CurrentLevel);
            else SceneLoader.ReloadActive();
        }

        public void ReturnToMenu()
        {
            SceneLoader.Load(mainMenuScene);
        }

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
