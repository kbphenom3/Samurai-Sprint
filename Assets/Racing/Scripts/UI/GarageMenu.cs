using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>
    /// Garage: pick a car (left card: drivetrain, weight, top speed, ratings), then one row per part
    /// (see Upgrades) showing what the equipped stage gives and what the next one would.
    /// Parts are bought per car. BUY gets the next stage for credits; the ◄ ► arrows
    /// switch between stages you already own, so parts can be downgraded and re-fitted for free.
    /// Stage 4 of every part is locked until its achievement is done – the row says what it needs.
    /// </summary>
    public class GarageMenu : MonoBehaviour
    {
        [SerializeField] TMP_Text creditsText;
        [SerializeField] TMP_Text[] levelTexts = new TMP_Text[Upgrades.Count];
        [SerializeField] TMP_Text[] costTexts = new TMP_Text[Upgrades.Count];
        [SerializeField] TMP_Text[] descTexts = new TMP_Text[Upgrades.Count];
        [SerializeField] Button[] buyButtons = new Button[Upgrades.Count];
        [SerializeField] Button[] downButtons = new Button[Upgrades.Count];
        [SerializeField] Button[] upButtons = new Button[Upgrades.Count];

        [Header("Car card")]
        [SerializeField] TMP_Text carName;
        [SerializeField] TMP_Text carStats;
        [SerializeField] TMP_Text carBlurb;

        void OnEnable() { Refresh(); MusicManager.EnterGarage(); }
        void OnDisable() => MusicManager.LeaveGarage();

#if UNITY_EDITOR
        // Editor-only test keys: F10 = +5000 credits, F11 = meet every stage-4 requirement
        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            var d = SaveSystem.Data;
            if (kb.f10Key.wasPressedThisFrame) { d.credits += 5000; SaveSystem.Save(); Refresh(); }
            if (kb.f11Key.wasPressedThisFrame)
            {
                d.bestRunPoints = Mathf.Max(d.bestRunPoints, 9000); d.topSpeedKmh = Mathf.Max(d.topSpeedKmh, 250f);
                d.perfectLaunches = Mathf.Max(d.perfectLaunches, 5); d.cleanFinishes = Mathf.Max(d.cleanFinishes, 1);
                d.championshipsCompleted = Mathf.Max(d.championshipsCompleted, 1);
                d.racesFinished = Mathf.Max(d.racesFinished, 10);
                d.tougeUnlocked = true;
                if (!d.wins.Contains("track2")) d.wins.Add("track2");
                if (!d.wins.Contains("track3")) d.wins.Add("track3");
                SaveSystem.Save(); Refresh();
            }
        }
#endif

        /// <summary>Pick the car to drive (and to upgrade): every car keeps its own parts.</summary>
        public void ChangeCar(int delta)
        {
            int i = (CarCatalog.CurrentIndex + delta + CarCatalog.Count) % CarCatalog.Count;
            SaveSystem.Data.carId = CarCatalog.Ids[i];
            SaveSystem.Save();
            var room = FindFirstObjectByType<CarShowroom>();
            if (room != null) room.Show(CarCatalog.Ids[i]);
            Sfx.Play("click");
            Refresh();
        }

        public void BuyPart(int i)
        {
            var p = (Part)i;
            if (Upgrades.Buy(p)) Sfx.Play(p == Part.Transmission ? $"shift_{Upgrades.Level(p)}" : "buy");
            else Sfx.Play("error");
            Refresh();
        }

        public void Downgrade(int i)
        {
            if (Upgrades.Equip((Part)i, Upgrades.Level((Part)i) - 1)) Sfx.Play("click");
            Refresh();
        }

        public void Upgrade(int i)
        {
            if (Upgrades.Equip((Part)i, Upgrades.Level((Part)i) + 1)) Sfx.Play("click");
            Refresh();
        }

        void Refresh()
        {
            int credits = SaveSystem.Data.credits;
            if (creditsText != null) creditsText.text = $"CREDITS  <color=#FFD54A>{credits:N0}</color>";
            int car = CarCatalog.CurrentIndex;
            RefreshCar(car);
            for (int i = 0; i < Upgrades.Count; i++)
            {
                var p = (Part)i;
                int lv = Upgrades.Level(p), owned = Upgrades.Owned(p), cost = Upgrades.NextCost(p);
                bool locked = Upgrades.NextLocked(p);

                if (Has(levelTexts, i))
                {
                    string pips = "";
                    for (int k = 1; k <= Upgrades.MaxLevel; k++)
                        pips += k <= lv ? "<color=#FFD54A>|</color>" : k <= owned ? "<color=#8888AA>|</color>" : "<color=#33334A>|</color>";
                    levelTexts[i].text = $"LV {lv}  {pips}";
                }
                if (Has(costTexts, i))
                    costTexts[i].text = cost < 0 ? "MAX" : locked ? "<color=#FF6A6A>LOCKED</color>" : $"{cost:N0}";
                if (Has(descTexts, i))
                    descTexts[i].text = locked ? $"{UpgradeEffects.Value(p, lv, car)}   <color=#FF8A6A>STAGE 4: {Upgrades.Stage4Requirements[i]}</color>"
                        : owned >= Upgrades.MaxLevel && lv == Upgrades.MaxLevel ? $"<color=#FFD54A>{Upgrades.Stage4Names[i]}: {UpgradeEffects.Value(p, lv, car)}</color>"
                        : UpgradeEffects.Line(p, lv, car);
                if (Has(buyButtons, i)) buyButtons[i].interactable = cost >= 0 && !locked && credits >= cost;
                if (Has(downButtons, i)) downButtons[i].interactable = lv > 0;
                if (Has(upButtons, i)) upButtons[i].interactable = lv < owned;
            }
        }

        void RefreshCar(int car)
        {
            if (carName != null) carName.text = CarCatalog.Names[car];
            if (carBlurb != null) carBlurb.text = CarCatalog.Blurbs[car];
            if (carStats == null) return;
            int top = Upgrades.Level(Part.TopSpeed);
            float kmh = CarCatalog.TopKmh[car] + top * UpgradeEffects.TopKmhPerStage;
            carStats.text =
                $"<color=#8C8CA8>DRIVETRAIN</color>  <color=#FFD54A>{CarCatalog.Drive[car]}</color>\n" +
                $"<color=#8C8CA8>WEIGHT</color>  {CarCatalog.WeightKg[car]:N0} kg\n" +
                $"<color=#8C8CA8>TOP SPEED</color>  {CarCatalog.TopKmh[car]:0} km/h" + (top > 0 ? $"  <color=#7CFF9A>({kmh:0} tuned)</color>" : "") + "\n" +
                Bar("POWER", CarCatalog.AccelRating(car)) + "\n" +
                Bar("HANDLING", CarCatalog.HandlingRating(car)) + "\n" +
                Bar("SPEED", CarCatalog.TopRating(car));
        }

        static string Bar(string label, float rating)
        {
            int n = Mathf.RoundToInt(rating);
            return $"<color=#8C8CA8>{label}</color>  <color=#FFD54A>{new string('|', n)}</color><color=#33334A>{new string('|', 10 - n)}</color>  {rating:0.0}";
        }

        static bool Has<T>(T[] a, int i) where T : Object => a != null && i < a.Length && a[i] != null;
    }
}
