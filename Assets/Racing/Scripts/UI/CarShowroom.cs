using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Main-menu turntable: shows the car picked in the garage. The Samurai is the show car itself;
    /// the other cars are display-only copies (no physics) parented to it so they spin with it.
    /// </summary>
    public class CarShowroom : MonoBehaviour
    {
        [SerializeField] string[] ids = System.Array.Empty<string>();
        [SerializeField] GameObject[] models = System.Array.Empty<GameObject>();

        Renderer[] samuraiRenderers;

        void Awake() => Show(CarCatalog.Current);

        public void Show(string id)
        {
            var fitter = GetComponent<RimFitter>();
            if (fitter != null) fitter.Apply(0);   // stock wheels back on while we swap cars
            if (samuraiRenderers == null)
            {
                var list = new System.Collections.Generic.List<Renderer>();
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    bool alt = false;
                    foreach (var m in models) if (m != null && r.transform.IsChildOf(m.transform)) { alt = true; break; }
                    if (!alt) list.Add(r);
                }
                samuraiRenderers = list.ToArray();
            }
            bool samurai = CarCatalog.Paintable(id);
            foreach (var r in samuraiRenderers) if (r != null) r.enabled = samurai;
            for (int i = 0; i < models.Length; i++)
            {
                bool on = i < ids.Length && ids[i] == id;
                if (models[i] != null) models[i].SetActive(on);
                if (on) BodyPaint.Apply(models[i], BodyPaint.Get(id));
            }
            if (fitter != null) fitter.Apply(SaveSystem.Data.rimStyle);
        }
    }
}
