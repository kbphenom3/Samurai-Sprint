using UnityEngine;

namespace Racing
{
    public enum Part { Engine, TopSpeed, Turbo, Transmission, Tires, Suspension, Nos, Brakes }

    /// <summary>
    /// The garage rules in one place: names, prices, what each stage needs to unlock, and the
    /// owned / equipped levels kept in the save file – per car (see Lists). Every part has stages 1-3 for credits and a
    /// stage 4 that is locked behind an achievement. Owned stages can be swapped freely, so the
    /// player can downgrade (e.g. run without NOS) and upgrade again at no cost.
    /// </summary>
    public static class Upgrades
    {
        public const int Count = 8;
        public const int MaxLevel = 4;

        public static readonly string[] Names =
            { "ENGINE", "TOP SPEED", "TURBOCHARGER", "TRANSMISSION", "TIRES", "SUSPENSION", "NITROUS (NOS)", "BRAKES" };

        public static readonly string[] Descriptions =
        {
            "More torque out of every corner",
            "Gearing and aero for a higher top speed",
            "Boost builds with revs: bigger turbo, more lag, more power",
            "Quicker shifts, new shift sound every stage",
            "More grip: carry speed through corners without sliding",
            "Stiffer and lower: less body roll, more stability",
            "Hold SHIFT to fire. Each stage: stronger and longer",
            "Brake later: harder stopping power from high speed",
        };

        public static readonly string[] Stage4Names =
        {
            "Twin-Cam Race Engine", "Land-Speed Kit", "Big Single Turbo", "Straight-Cut Race Box",
            "Racing Slicks", "Coilover Race Kit", "Twin-Bottle Wet Shot", "Carbon-Ceramic Brakes"
        };

        public static readonly string[] Stage4Requirements =
        {
            "Score 9,000 points in one championship",
            "Reach 250 km/h in a race",
            "Land 5 perfect launches",
            "Win MIDNIGHT RUN in 1st place",
            "Win CANYON TWIST in 1st place",
            "Finish a race without touching a wall",
            "Complete the full championship",
            "Finish 10 races",
        };

        static readonly int[][] Costs =
        {
            new[] { 250, 550, 1000, 1600 },   // engine
            new[] { 250, 550, 1000, 1600 },   // top speed
            new[] { 300, 650, 1100, 1700 },   // turbo
            new[] { 300, 600, 1100, 1500 },   // transmission
            new[] { 200, 450, 850, 1400 },    // tires
            new[] { 200, 450, 850, 1400 },    // suspension
            new[] { 400, 800, 1300, 2000 },   // NOS
            new[] { 200, 450, 850, 1400 },    // brakes
        };

        static SaveData D => SaveSystem.Data;

        /// <summary>Makes sure the part lists exist and carries v1 saves (separate fields) over.</summary>
        public static void Migrate(SaveData d)
        {
            if (d.parts == null) d.parts = new System.Collections.Generic.List<int>();
            if (d.owned == null) d.owned = new System.Collections.Generic.List<int>();
            if (d.wins == null) d.wins = new System.Collections.Generic.List<string>();
            bool fresh = d.parts.Count == 0;
            while (d.parts.Count < Count) d.parts.Add(0);
            while (d.owned.Count < Count) d.owned.Add(0);
            if (fresh)
            {
                d.parts[(int)Part.Engine] = d.engineLevel;
                d.parts[(int)Part.TopSpeed] = d.topSpeedLevel;
                d.parts[(int)Part.Turbo] = d.turboLevel;
                d.parts[(int)Part.Transmission] = d.gearboxLevel;
                if (d.raceBoxUnlocked && !d.wins.Contains("track3")) d.wins.Add("track3");
            }
            for (int i = 0; i < Count; i++)
            {
                d.parts[i] = Mathf.Clamp(d.parts[i], 0, MaxLevel);
                d.owned[i] = Mathf.Clamp(Mathf.Max(d.owned[i], d.parts[i]), 0, MaxLevel);
            }
        }

        /// <summary>
        /// The equipped / owned lists of the car currently picked in the garage. The Samurai uses
        /// the original lists (so its existing upgrades carry over); every other car gets its own
        /// entry, starting stock. Credits and stage-4 unlocks are shared across all cars.
        /// </summary>
        static void Lists(out System.Collections.Generic.List<int> parts, out System.Collections.Generic.List<int> owned)
        {
            var d = D;
            string id = CarCatalog.Current;
            if (CarCatalog.Paintable(id)) { parts = d.parts; owned = d.owned; Pad(parts); Pad(owned); return; }
            if (d.garage == null) d.garage = new System.Collections.Generic.List<CarParts>();
            var e = d.garage.Find(c => c.carId == id);
            if (e == null) { e = new CarParts { carId = id }; d.garage.Add(e); }
            if (e.parts == null) e.parts = new System.Collections.Generic.List<int>();
            if (e.owned == null) e.owned = new System.Collections.Generic.List<int>();
            Pad(e.parts); Pad(e.owned);
            parts = e.parts; owned = e.owned;
        }

        static void Pad(System.Collections.Generic.List<int> l) { while (l.Count < Count) l.Add(0); }

        public static int Level(Part p) { Lists(out var parts, out _); return parts[(int)p]; }
        public static int Owned(Part p) { Lists(out _, out var owned); return owned[(int)p]; }

        /// <summary>Price of the next stage, or -1 when everything is bought.</summary>
        public static int NextCost(Part p)
        {
            int o = Owned(p);
            return o >= MaxLevel ? -1 : Costs[(int)p][o];
        }

        public static bool Stage4Unlocked(Part p) => Stage4Unlocked(p, D);

        public static bool Stage4Unlocked(Part p, SaveData d)
        {
            switch (p)
            {
                case Part.Engine: return Mathf.Max(d.bestRunPoints, d.championshipHighScore) >= 9000;
                case Part.TopSpeed: return d.topSpeedKmh >= 250f;
                case Part.Turbo: return d.perfectLaunches >= 5;
                case Part.Transmission: return d.wins.Contains("track3") || d.raceBoxUnlocked;
                case Part.Tires: return d.wins.Contains("track2");
                case Part.Suspension: return d.cleanFinishes >= 1;
                case Part.Brakes: return d.racesFinished >= 10;
                default: return d.championshipsCompleted >= 1;
            }
        }

        /// <summary>The next stage exists but is still locked behind its achievement.</summary>
        public static bool NextLocked(Part p) => Owned(p) == MaxLevel - 1 && !Stage4Unlocked(p);

        public static bool Buy(Part p)
        {
            int cost = NextCost(p);
            if (cost < 0 || NextLocked(p) || D.credits < cost) return false;
            D.credits -= cost;
            Lists(out var parts, out var owned);
            owned[(int)p] = owned[(int)p] + 1;
            parts[(int)p] = owned[(int)p];
            SaveSystem.Save();
            return true;
        }

        /// <summary>Equip a different owned stage (downgrade / upgrade without paying again).</summary>
        public static bool Equip(Part p, int level)
        {
            level = Mathf.Clamp(level, 0, Owned(p));
            if (level == Level(p)) return false;
            Lists(out var parts, out _);
            parts[(int)p] = level;
            SaveSystem.Save();
            return true;
        }

        /// <summary>Which stage-4 parts are unlocked now (bitmask), to spot new unlocks after a race.</summary>
        public static int UnlockMask(SaveData d)
        {
            int m = 0;
            for (int i = 0; i < Count; i++) if (Stage4Unlocked((Part)i, d)) m |= 1 << i;
            return m;
        }
    }
}
