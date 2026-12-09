using System;
using System.Collections.Generic;

namespace Racing
{
    /// <summary>Everything written to save.json. JsonUtility needs plain serializable classes.</summary>
    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public int championshipHighScore;
        public int credits;
        public int engineLevel;
        public int topSpeedLevel;
        public int turboLevel;
        public int gearboxLevel;          // (v1 fields above are migrated into parts/owned)
        public bool raceBoxUnlocked;

        // ---- v2: parts (see Upgrades.Part) – equipped level and highest level owned, 0-4
        public List<int> parts = new List<int>();
        public List<int> owned = new List<int>();
        // ---- v3: every other car keeps its own parts (the lists above are the Samurai's)
        public List<CarParts> garage = new List<CarParts>();

        // ---- career stats that unlock the stage-4 parts
        public List<string> wins = new List<string>();     // trackIds won in 1st place against rivals
        public int perfectLaunches;
        public float topSpeedKmh;
        public int cleanFinishes;                           // races finished without touching a wall
        public int championshipsCompleted;
        public int bestRunPoints;
        public int racesFinished;
        public bool tougeUnlocked;
        public int rimColor;            // index into CarPaint rim colours
        public int rimStyle;            // 0 = stock wheels, 1.. = RimFitter aftermarket wheels (any car)

        // ---- cosmetics / preferences
        public int paintColor = 1;      // index into CarPaint colours
        public int paintStyle;          // 0 = solid (A), 1 = livery (B)
        public int cameraMode;
        public string carId = "samurai";   // CarCatalog id of the car you drive
        public int layoutVersion;       // bumped when a track's shape changes (see GhostData.LayoutVersion)
        public List<TrackRecord> tracks = new List<TrackRecord>();
        public GameSettings settings = new GameSettings();
    }

    [Serializable]
    public class CarParts
    {
        public string carId;
        public int paint = -1;   // BodyPaint swatch, -1 = factory colour
        public List<int> parts = new List<int>();
        public List<int> owned = new List<int>();
    }

    [Serializable]
    public class TrackRecord
    {
        public string trackId;
        public float bestLapTime = -1f;   // -1 = no record yet
        public float bestRaceTime = -1f;
        public int bestScore;
        public float[] winTimes = { -1f, -1f, -1f, -1f };   // best winning race time per rival skill (EASY..EXPERT)
    }

    [Serializable]
    public class GameSettings
    {
        public float masterVolume = 0.8f;
        public float carVolume = 1f;      // engine, turbo, shifts, exhaust, nitrous
        public float sfxVolume = 1f;      // menus, countdown, checkpoints, results
        public float musicVolume = 0.8f;  // menu music / soundtrack
        public int qualityLevel = -1;     // -1 = keep the project default
        public bool showGhost = true;
        public int aiDifficulty = 1;      // 0 Easy, 1 Normal, 2 Hard, 3 Expert (see AIDifficulty)
        public int catchUp = 2;           // 0 Off, 1 Subtle, 2 Moderate, 3 Strong
    }

    [Flags]
    public enum RecordFlags
    {
        None = 0,
        BestLap = 1,
        BestRace = 2,
        BestScore = 4
    }

    /// <summary>Result of one race, handed from the track scene to the Results scene via GameManager.</summary>
    [Serializable]
    public class RaceResult
    {
        public string trackId;
        public string trackName;
        public bool finished;
        public float raceTime;
        public float bestLap;
        public int position;
        public int totalRacers;
        public int checkpointPoints;
        public int timeBonus;
        public int positionBonus;
        public int points;
        public int creditsEarned;
        public bool perfectLaunch;
        public bool unlockedRaceBox;
        public float topSpeedKmh;
        public int wallHits;
        public string failReason = "";
        public int difficultyBonus;      // extra (or fewer) credits from the rival skill setting on a win
        public List<string> newUnlocks = new List<string>();
        public List<string> standings = new List<string>();   // final classification, one formatted line per racer
        public RecordFlags records;
    }
}
