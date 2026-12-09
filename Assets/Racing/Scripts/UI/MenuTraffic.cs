using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Distant highway traffic for the menu backdrop: pairs of headlights (one way) and taillights
    /// (the other way) streaking along an elevated road, each leaving a short light trail.
    /// </summary>
    public class MenuTraffic : MonoBehaviour
    {
        [SerializeField] Material additive;
        [SerializeField] int carsPerLane = 7;
        [SerializeField] float length = 360f;
        [SerializeField] Vector2 speedRange = new Vector2(28f, 46f);

        Transform[] cars;
        float[] speeds;
        int[] dirs;

        void Start()
        {
            int n = carsPerLane * 2;
            cars = new Transform[n];
            speeds = new float[n];
            dirs = new int[n];
            for (int i = 0; i < n; i++)
            {
                bool head = i < carsPerLane;
                dirs[i] = head ? 1 : -1;
                speeds[i] = Random.Range(speedRange.x, speedRange.y);
                var car = new GameObject(head ? "Headlights" : "Taillights").transform;
                car.SetParent(transform, false);
                car.localPosition = new Vector3(Random.Range(-length * 0.5f, length * 0.5f), 0f, head ? -2.2f : 2.2f);
                Color c = head ? new Color(1f, 0.95f, 0.8f) : new Color(1f, 0.08f, 0.05f);
                for (int s = -1; s <= 1; s += 2)
                {
                    var lamp = new GameObject("Lamp").transform;
                    lamp.SetParent(car, false);
                    lamp.localPosition = new Vector3(0f, 0f, s * 0.7f);
                    var tr = lamp.gameObject.AddComponent<TrailRenderer>();
                    tr.sharedMaterial = additive;
                    tr.time = 0.35f;
                    tr.widthMultiplier = 0.35f;
                    tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
                    var g = new Gradient();
                    g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                              new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                    tr.colorGradient = g;
                    tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                cars[i] = car;
            }
        }

        void Update()
        {
            for (int i = 0; i < cars.Length; i++)
            {
                var p = cars[i].localPosition;
                p.x += dirs[i] * speeds[i] * Time.deltaTime;
                if (Mathf.Abs(p.x) > length * 0.5f)
                {
                    p.x = -dirs[i] * length * 0.5f;
                    cars[i].localPosition = p;
                    foreach (var tr in cars[i].GetComponentsInChildren<TrailRenderer>()) tr.Clear();
                    speeds[i] = Random.Range(speedRange.x, speedRange.y);
                    continue;
                }
                cars[i].localPosition = p;
            }
        }
    }
}
