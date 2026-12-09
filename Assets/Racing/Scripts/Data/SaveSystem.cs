using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Racing
{
    [Serializable]
    public class ProfileInfo
    {
        public int id;
        public string name;
        public string created;
    }

    [Serializable]
    public class ProfileIndex
    {
        public int active;
        public int nextId;
        public List<ProfileInfo> profiles = new List<ProfileInfo>();
    }

    /// <summary>
    /// Save files in Application.persistentDataPath:
    ///   profiles.json        – the driver profiles and which one is active
    ///   profile_{id}.json    – one SaveData per profile (records, garage, paint, career stats)
    ///   ghost_p{id}_{track}.json – best-lap ghosts per profile
    ///   settings.json        – audio/graphics settings, shared by every profile
    /// Every write goes to a temp file first so a crash mid-write can't corrupt a save.
    /// A v1 save (save.json + ghost_{track}.json) is migrated into the first profile.
    /// </summary>
    public static class SaveSystem
    {
        public const int MaxProfiles = 5;
        const string IndexFile = "profiles.json";
        const string SettingsFile = "settings.json";
        const string LegacyFile = "save.json";

        static ProfileIndex index;
        static SaveData data;
        static GameSettings settings;
        static Dictionary<string, TrackRecord> lookup;

        static string Dir => Application.persistentDataPath;
        static string P(string file) => Path.Combine(Dir, file);
        static string ProfilePath(int id) => P($"profile_{id}.json");
        public static string SavePath => ProfilePath(Profiles.active);

        public static event Action ProfileChanged;

        public static SaveData Data
        {
            get
            {
                if (data == null) Load();
                return data;
            }
        }

        public static GameSettings Settings
        {
            get
            {
                if (settings == null) LoadSettings();
                return settings;
            }
        }

        public static ProfileIndex Profiles
        {
            get
            {
                if (index == null) LoadIndex();
                return index;
            }
        }

        public static ProfileInfo ActiveProfile => Profiles.profiles.Find(p => p.id == Profiles.active);
        public static string ActiveName => ActiveProfile != null ? ActiveProfile.name : "Driver";

        // ------------------------------------------------------------------ loading

        static void LoadIndex()
        {
            index = ReadJson<ProfileIndex>(P(IndexFile));
            if (index != null && index.profiles != null && index.profiles.Count > 0)
            {
                if (index.profiles.Find(p => p.id == index.active) == null) index.active = index.profiles[0].id;
                return;
            }

            // first run (or v1 save): create "Driver 1" and carry the old save over
            index = new ProfileIndex { active = 0, nextId = 1 };
            index.profiles.Add(new ProfileInfo { id = 0, name = "Driver 1", created = DateTime.Now.ToString("yyyy-MM-dd") });
            try
            {
                if (File.Exists(P(LegacyFile)) && !File.Exists(ProfilePath(0))) File.Copy(P(LegacyFile), ProfilePath(0));
                foreach (var f in Directory.GetFiles(Dir, "ghost_*.json"))
                {
                    string n = Path.GetFileName(f);
                    if (n.StartsWith("ghost_p")) continue;
                    string dest = P("ghost_p0_" + n.Substring("ghost_".Length));
                    if (!File.Exists(dest)) File.Copy(f, dest);
                }
            }
            catch (Exception e) { Debug.LogWarning($"[SaveSystem] Migration skipped: {e.Message}"); }
            WriteJson(P(IndexFile), index);
        }

        static void LoadSettings()
        {
            settings = ReadJson<GameSettings>(P(SettingsFile));
            if (settings == null)
            {
                // carry over v1 settings from the old save if there is one
                var legacy = ReadJson<SaveData>(P(LegacyFile));
                settings = legacy != null && legacy.settings != null ? legacy.settings : new GameSettings();
                WriteJson(P(SettingsFile), settings);
            }
        }

        public static void Load()
        {
            _ = Profiles;
            data = ReadJson<SaveData>(SavePath) ?? new SaveData();
            if (data.tracks == null) data.tracks = new List<TrackRecord>();
            Upgrades.Migrate(data);

            // Canyon Twist got hills (layout 2): records and the ghost from the flat version no longer apply
            if (data.layoutVersion < GhostData.LayoutVersion)
            {
                data.tracks.RemoveAll(t => t != null && t.trackId == "track2");
                try { File.Delete(GhostPath("track2")); File.Delete(GhostPath("track2") + ".bak"); } catch { /* ignore */ }
                data.layoutVersion = GhostData.LayoutVersion;
            }

            lookup = new Dictionary<string, TrackRecord>();
            foreach (var t in data.tracks)
                if (t != null && !string.IsNullOrEmpty(t.trackId))
                    lookup[t.trackId] = t;
        }

        public static void Save()
        {
            WriteJson(SavePath, Data);
            WriteJson(P(SettingsFile), Settings);
        }

        public static void SaveSettings() => WriteJson(P(SettingsFile), Settings);

        // ------------------------------------------------------------------ profiles

        /// <summary>Creates a profile, makes it active and returns it (null if full or the name is empty).</summary>
        public static ProfileInfo CreateProfile(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || Profiles.profiles.Count >= MaxProfiles) return null;
            if (name.Length > 16) name = name.Substring(0, 16);
            var p = new ProfileInfo { id = index.nextId++, name = name, created = DateTime.Now.ToString("yyyy-MM-dd") };
            index.profiles.Add(p);
            SelectProfile(p.id);
            return p;
        }

        public static void SelectProfile(int id)
        {
            if (Profiles.profiles.Find(p => p.id == id) == null) return;
            if (data != null) WriteJson(SavePath, data);
            index.active = id;
            WriteJson(P(IndexFile), index);
            Load();
            ProfileChanged?.Invoke();
        }

        /// <summary>Wipes a profile's progress (records, garage, credits, stats, ghosts) but keeps its name.</summary>
        public static void ResetProfile(int id)
        {
            DeleteFiles(id);
            WriteJson(ProfilePath(id), new SaveData());
            if (id == Profiles.active) { Load(); ProfileChanged?.Invoke(); }
        }

        /// <summary>Deletes a profile entirely. There is always at least one profile.</summary>
        public static void DeleteProfile(int id)
        {
            var p = Profiles.profiles.Find(x => x.id == id);
            if (p == null) return;
            DeleteFiles(id);
            index.profiles.Remove(p);
            if (index.profiles.Count == 0)
                index.profiles.Add(new ProfileInfo { id = index.nextId++, name = "Driver 1", created = DateTime.Now.ToString("yyyy-MM-dd") });
            if (index.active == id) { data = null; SelectProfile(index.profiles[0].id); }
            else WriteJson(P(IndexFile), index);
        }

        static void DeleteFiles(int id)
        {
            try
            {
                if (File.Exists(ProfilePath(id))) File.Delete(ProfilePath(id));
                if (File.Exists(ProfilePath(id) + ".bak")) File.Delete(ProfilePath(id) + ".bak");
                foreach (var f in Directory.GetFiles(Dir, $"ghost_p{id}_*.json*")) File.Delete(f);
            }
            catch (Exception e) { Debug.LogWarning($"[SaveSystem] Could not delete files: {e.Message}"); }
        }

        /// <summary>Reads another profile's save without switching to it (for the profile list).</summary>
        public static SaveData PeekProfile(int id) => id == Profiles.active ? Data : ReadJson<SaveData>(ProfilePath(id));

        // ------------------------------------------------------------------ records

        public static bool TryGetRecord(string trackId, out TrackRecord record)
        {
            _ = Data;
            return lookup.TryGetValue(trackId, out record);
        }

        public static TrackRecord GetOrCreateRecord(string trackId)
        {
            _ = Data;
            if (!lookup.TryGetValue(trackId, out var record))
            {
                record = new TrackRecord { trackId = trackId };
                lookup[trackId] = record;
                data.tracks.Add(record);
            }
            return record;
        }

        /// <summary>Updates the track's records and saves if anything improved.</summary>
        public static RecordFlags SubmitRace(string trackId, float raceTime, float bestLap, int score, bool finished)
        {
            var r = GetOrCreateRecord(trackId);
            var flags = RecordFlags.None;

            if (bestLap > 0f && (r.bestLapTime < 0f || bestLap < r.bestLapTime))
            {
                r.bestLapTime = bestLap;
                flags |= RecordFlags.BestLap;
            }
            if (finished && (r.bestRaceTime < 0f || raceTime < r.bestRaceTime))
            {
                r.bestRaceTime = raceTime;
                flags |= RecordFlags.BestRace;
            }
            if (score > r.bestScore)
            {
                r.bestScore = score;
                flags |= RecordFlags.BestScore;
            }

            if (flags != RecordFlags.None) Save();
            return flags;
        }

        /// <summary>Best time for a race won against rivals at the given skill level. True if it's a new best.</summary>
        public static bool SubmitWinTime(string trackId, int difficulty, float raceTime)
        {
            var r = GetOrCreateRecord(trackId);
            if (r.winTimes == null || r.winTimes.Length < 4)
            {
                var w = new float[] { -1f, -1f, -1f, -1f };
                if (r.winTimes != null) for (int i = 0; i < r.winTimes.Length && i < 4; i++) w[i] = r.winTimes[i];
                r.winTimes = w;
            }
            difficulty = Mathf.Clamp(difficulty, 0, 3);
            if (r.winTimes[difficulty] > 0f && raceTime >= r.winTimes[difficulty]) return false;
            r.winTimes[difficulty] = raceTime;
            Save();
            return true;
        }

        public static bool SubmitChampionshipScore(int score)
        {
            if (score <= Data.championshipHighScore) return false;
            data.championshipHighScore = score;
            Save();
            return true;
        }

        // ------------------------------------------------------------------ ghosts

        static string GhostPath(string trackId) => P($"ghost_p{Profiles.active}_{trackId}.json");

        public static void SaveGhost(GhostData ghost)
        {
            if (ghost == null || string.IsNullOrEmpty(ghost.trackId)) return;
            ghost.layout = GhostData.LayoutVersion;
            WriteJson(GhostPath(ghost.trackId), ghost, false);
        }

        public static GhostData LoadGhost(string trackId)
        {
            var g = ReadJson<GhostData>(GhostPath(trackId));
            return g != null && g.layout == GhostData.LayoutVersion ? g : null;   // ignore ghosts from an older track layout
        }

        /// <summary>Deletes this profile's records and ghosts; keeps settings, garage and career stats.</summary>
        public static void ResetRecords()
        {
            // every ghost file of this profile, whether or not it still has a record entry
            try
            {
                foreach (var f in Directory.GetFiles(Dir, $"ghost_p{Profiles.active}_*.json*"))
                    try { File.Delete(f); } catch { /* ignore */ }
            }
            catch { /* ignore */ }
            data.tracks.Clear();
            data.championshipHighScore = 0;
            lookup = new Dictionary<string, TrackRecord>();
            Save();
        }

        // ------------------------------------------------------------------ io

        /// <summary>Reads a save; if it's missing, empty or corrupt, falls back to the .bak copy kept by the last write.</summary>
        static T ReadJson<T>(string path) where T : class
        {
            var v = TryRead<T>(path);
            if (v != null) return v;
            var bak = TryRead<T>(path + ".bak");
            if (bak != null) Debug.LogWarning($"[SaveSystem] {Path.GetFileName(path)} recovered from backup");
            return bak;
        }

        static T TryRead<T>(string path) where T : class
        {
            try
            {
                if (!File.Exists(path)) return null;
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return null;
                return JsonUtility.FromJson<T>(json);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveSystem] {Path.GetFileName(path)} unreadable: {e.Message}");
            }
            return null;
        }

        static void WriteJson(string path, object value, bool pretty = true)
        {
            try
            {
                // write the new copy first, then swap it in atomically; the previous save is kept as .bak
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(value, pretty));
                if (!File.Exists(path)) File.Move(tmp, path);
                else
                {
                    try { File.Replace(tmp, path, path + ".bak", true); }
                    catch (Exception)
                    {
                        // platforms without an atomic replace (the browser's virtual file system):
                        // keep the backup by copy, then swap the new file in
                        File.Copy(path, path + ".bak", true);
                        File.Delete(path);
                        File.Move(tmp, path);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveSystem] Could not write {Path.GetFileName(path)}: {e.Message}");
            }
        }
    }
}
