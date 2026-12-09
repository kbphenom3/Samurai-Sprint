using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Studio lighting for the garage and paint shop: a soft white key light, a fill from the other
    /// side, a back light for the silhouette and a top light for the paint and roof, plus a brighter
    /// ambient – so paint colours, rims and body lines read clearly. Fades in/out with the garage;
    /// the moody neon of the main menu stays as it was.
    /// </summary>
    public class ShowroomLighting : MonoBehaviour
    {
        static ShowroomLighting instance;
        static bool wanted;

        Light[] lights;
        readonly System.Collections.Generic.List<Light> carLights = new System.Collections.Generic.List<Light>();
        readonly System.Collections.Generic.List<float> carLightBase = new System.Collections.Generic.List<float>();
        float[] full;
        float level;
        float baseAmbient = -1f;
        Color baseAmbientColor;

        public static void Set(bool on)
        {
            wanted = on;
            if (on && instance == null)
            {
                var showCar = FindFirstObjectByType<CarShowroom>();
                if (showCar == null) return;
                var go = new GameObject("ShowroomLighting");
                go.transform.position = new Vector3(showCar.transform.position.x, 0f, showCar.transform.position.z);
                instance = go.AddComponent<ShowroomLighting>();
            }
        }

        void Awake()
        {
            Vector3 c = transform.position + Vector3.up * 0.6f;
            lights = new[]
            {
                Spot("Key",  new Vector3(-3.5f, 4.5f, -4.5f), c, 22f, new Color(1f, 0.97f, 0.92f), true),
                Spot("Fill", new Vector3(4.5f, 3f, -3.5f),   c, 12f, new Color(0.9f, 0.95f, 1f), false),
                Spot("Back", new Vector3(1.5f, 4f, 5.5f),    c, 14f, new Color(1f, 1f, 1f), false),
                Spot("Top",  new Vector3(0f, 6.5f, 0.3f),    c, 10f, new Color(1f, 1f, 1f), false),
            };
            full = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++) { full[i] = lights[i].intensity; lights[i].intensity = 0f; }
            // the show car's own head/tail lights wash the body out under studio light: dim them
            var room = FindFirstObjectByType<CarShowroom>();
            if (room != null)
                foreach (var l in room.GetComponentsInChildren<Light>(true))
                    if (l.name.StartsWith("Headlight") || l.name == "TailGlow") { carLights.Add(l); carLightBase.Add(l.intensity); }
            baseAmbient = RenderSettings.ambientIntensity;
            baseAmbientColor = RenderSettings.ambientLight;
        }

        Light Spot(string n, Vector3 offset, Vector3 target, float intensity, Color col, bool shadows)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            go.transform.position = transform.position + offset;
            go.transform.LookAt(target);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.range = 20f;
            l.spotAngle = 70f; l.innerSpotAngle = 35f;
            l.intensity = intensity;
            l.color = col;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            return l;
        }

        void Update()
        {
            level = Mathf.MoveTowards(level, wanted ? 1f : 0f, Time.unscaledDeltaTime * 2.5f);
            for (int i = 0; i < lights.Length; i++)
            {
                lights[i].intensity = full[i] * level;
                lights[i].enabled = level > 0.001f;
            }
            for (int i = 0; i < carLights.Count; i++) if (carLights[i] != null) carLights[i].intensity = carLightBase[i] * (1f - 0.85f * level);
            RenderSettings.ambientIntensity = Mathf.Lerp(baseAmbient, Mathf.Max(baseAmbient, 1.15f), level);
            RenderSettings.ambientLight = Color.Lerp(baseAmbientColor, new Color(0.45f, 0.45f, 0.5f), level);
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
            for (int i = 0; i < carLights.Count; i++) if (carLights[i] != null) carLights[i].intensity = carLightBase[i];
            if (baseAmbient >= 0f) { RenderSettings.ambientIntensity = baseAmbient; RenderSettings.ambientLight = baseAmbientColor; }
        }
    }
}
