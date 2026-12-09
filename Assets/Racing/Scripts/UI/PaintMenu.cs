using TMPro;
using UnityEngine;

namespace Racing
{
    /// <summary>Paint shop on the main menu: pick a colour and a style, previewed live on the show car.</summary>
    public class PaintMenu : MonoBehaviour
    {
        [SerializeField] TMP_Text selectionText;
        [SerializeField] RectTransform[] swatchFrames = new RectTransform[10];
        [SerializeField] RectTransform[] rimFrames = new RectTransform[8];
        [SerializeField] TMP_Text carText;
        [SerializeField] TMP_Text carBlurb;
        [SerializeField] CanvasGroup paintGroup;   // swatches, styles, rim colours: only for the Samurai
        [SerializeField] TMP_Text wheelText;       // aftermarket wheels: every car

        CarPaint preview;
        CarShowroom showroom;

        /// <summary>Garage car picker: cycles through CarCatalog.</summary>
        public void ChangeCar(int delta)
        {
            int i = CarCatalog.IndexOf(CarCatalog.Current);
            i = (i + delta + CarCatalog.Count) % CarCatalog.Count;
            SaveSystem.Data.carId = CarCatalog.Ids[i];
            SaveSystem.Save();
            Refresh();
        }

        void OnDisable() => MusicManager.LeaveGarage();

        void OnEnable()
        {
            MusicManager.EnterGarage();
            if (preview == null) preview = FindFirstObjectByType<CarPaint>();
            if (showroom == null) showroom = FindFirstObjectByType<CarShowroom>();
            Refresh();
        }

        public void SelectColor(int index)
        {
            BodyPaint.Set(CarCatalog.Current, Mathf.Clamp(index, 0, CarPaint.ColorNames.Length - 1));
            SaveSystem.Save();
            Refresh();
        }

        public void SelectRim(int index)
        {
            SaveSystem.Data.rimColor = Mathf.Clamp(index, 0, CarPaint.RimNames.Length - 1);
            SaveSystem.Save();
            Refresh();
        }

        public void ChangeWheels(int delta)
        {
            int n = RimFitter.Count;
            SaveSystem.Data.rimStyle = (SaveSystem.Data.rimStyle + delta + n) % n;
            SaveSystem.Save();
            Refresh();
        }

        public void SelectStyle(int style)
        {
            // other cars: the left button is FACTORY (their own colour back)
            if (!CarCatalog.Paintable(CarCatalog.Current)) { if (style == 0) BodyPaint.Set(CarCatalog.Current, -1); SaveSystem.Save(); Refresh(); return; }
            SaveSystem.Data.paintStyle = Mathf.Clamp(style, 0, 1);
            SaveSystem.Save();
            Refresh();
        }

        /// <summary>Livery and rim colours only work on the Samurai; on other cars SOLID becomes FACTORY.</summary>
        void SetSamuraiOnly(bool samurai)
        {
            if (paintGroup == null) return;
            foreach (var b in paintGroup.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                string n = b.name;
                bool rimSwatch = n.StartsWith("Rim");
                bool livery = n.StartsWith("Livery");
                bool solid = n.StartsWith("Solid");
                if (!rimSwatch && !livery && !solid) continue;
                if (solid)
                {
                    var label = b.GetComponentInChildren<TMP_Text>();
                    if (label != null) label.text = samurai ? "SOLID" : "FACTORY";
                    continue;
                }
                b.interactable = samurai;
                if (!b.TryGetComponent(out CanvasGroup g)) g = b.gameObject.AddComponent<CanvasGroup>();
                g.alpha = samurai ? 1f : 0.25f;
            }
        }

        void Refresh()
        {
            int c = SaveSystem.Data.paintColor, s = SaveSystem.Data.paintStyle;
            int rim = Mathf.Clamp(SaveSystem.Data.rimColor, 0, CarPaint.RimNames.Length - 1);
            if (preview != null) { preview.Apply(c, s); preview.ApplyRims(rim); }
            string car = CarCatalog.Current;
            int ci = CarCatalog.IndexOf(car);
            if (showroom != null) showroom.Show(car);
            if (wheelText != null) wheelText.text = RimFitter.StyleNames[Mathf.Clamp(SaveSystem.Data.rimStyle, 0, RimFitter.Count - 1)];
            if (carText != null) carText.text = CarCatalog.Names[ci];
            if (carBlurb != null) carBlurb.text = CarCatalog.Blurbs[ci];
            bool paintable = CarCatalog.Paintable(car);
            // every car takes a colour; livery and rim colours are Samurai-only
            if (paintGroup != null) { paintGroup.alpha = 1f; paintGroup.interactable = true; }
            int other = BodyPaint.Get(car);
            if (!paintable) c = other;
            SetSamuraiOnly(paintable);
            if (selectionText != null)
                selectionText.text = paintable
                    ? $"{CarPaint.ColorNames[Mathf.Clamp(c, 0, 9)]} / {(s == 1 ? "LIVERY" : "SOLID")} / {CarPaint.RimNames[rim]} RIMS"
                    : other < 0 ? "FACTORY COLOUR - PICK A SWATCH TO REPAINT" : $"{CarPaint.ColorNames[Mathf.Clamp(other, 0, 9)]} / FACTORY TRIM";
            for (int i = 0; i < rimFrames.Length; i++)
                if (rimFrames[i] != null) rimFrames[i].localScale = i == rim ? Vector3.one * 1.18f : Vector3.one;
            for (int i = 0; i < swatchFrames.Length; i++)
                if (swatchFrames[i] != null) swatchFrames[i].localScale = i == c ? Vector3.one * 1.15f : Vector3.one;
        }
    }
}
