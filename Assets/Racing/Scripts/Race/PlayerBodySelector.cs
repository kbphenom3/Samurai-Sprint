using System;
using System.Reflection;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// The player chassis carries every garage car's body shell; this shows the one picked in the
    /// garage (CarCatalog) and hides the rest. It also fits that car's own MVC engine (name/index,
    /// aspiration, turbo/supercharger, power and torque curves) before the vehicle starts, so each
    /// car sounds and pulls like itself – the 2JZ, the V8, the screaming V10, the EJ25 boxer, the
    /// electric Taycan. Runs before anything measures the body or starts the engine.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class PlayerBodySelector : MonoBehaviour
    {
        [Serializable]
        public class EngineSpec
        {
            public string engineName, turbochargerName, superchargerName;
            public int engineIndex, aspiration, turbochargerIndex, superchargerIndex;
            public bool isTurbocharged, isSupercharged, useExhaustEffects;
            public float peakPowerRPM, peakTorqueRPM;
            public AnimationCurve powerCurve, torqueCurve;
        }

        [SerializeField] GameObject samuraiBody;
        [SerializeField] string[] ids = Array.Empty<string>();
        [SerializeField] GameObject[] bodies = Array.Empty<GameObject>();
        [SerializeField] EngineSpec[] engines = Array.Empty<EngineSpec>();

        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        void Awake()
        {
            string id = CarCatalog.Current;
            bool samurai = CarCatalog.Paintable(id);
            if (samuraiBody != null) samuraiBody.SetActive(samurai);
            for (int i = 0; i < bodies.Length; i++)
            {
                bool on = !samurai && i < ids.Length && ids[i] == id;
                if (bodies[i] != null) bodies[i].SetActive(on);
                if (on) BodyPaint.Apply(bodies[i], BodyPaint.Get(id));
                if (on && i < engines.Length && engines[i] != null && !string.IsNullOrEmpty(engines[i].engineName))
                    FitEngine(engines[i]);
            }
        }

        void FitEngine(EngineSpec e)
        {
            Component vehicle = null;
            foreach (var c in GetComponents<MonoBehaviour>())
                if (c != null && c.GetType().Name == "Vehicle") { vehicle = c; break; }
            if (vehicle == null) return;
            try
            {
                var type = vehicle.GetType();
                var f = type.GetField("behaviour", Flags);
                var p = f == null ? type.GetProperty("Behaviour", Flags) : null;
                object beh = f != null ? f.GetValue(vehicle) : p != null ? p.GetValue(vehicle) : null;
                if (beh == null) return;
                Set(beh, "engineName", e.engineName);
                Set(beh, "engineIndex", e.engineIndex);
                Set(beh, "aspiration", e.aspiration);
                Set(beh, "isTurbocharged", e.isTurbocharged);
                Set(beh, "isSupercharged", e.isSupercharged);
                Set(beh, "turbochargerName", e.turbochargerName);
                Set(beh, "turbochargerIndex", e.turbochargerIndex);
                Set(beh, "superchargerName", e.superchargerName);
                Set(beh, "superchargerIndex", e.superchargerIndex);
                Set(beh, "useExhaustEffects", e.useExhaustEffects);
                Set(beh, "peakPowerRPM", e.peakPowerRPM);
                Set(beh, "peakTorqueRPM", e.peakTorqueRPM);
                if (e.powerCurve != null && e.powerCurve.length > 0) Set(beh, "powerCurve", e.powerCurve);
                if (e.torqueCurve != null && e.torqueCurve.length > 0) Set(beh, "torqueCurve", e.torqueCurve);
                if (f != null) f.SetValue(vehicle, beh); else if (p != null && p.CanWrite) p.SetValue(vehicle, beh);
                Dev.Log($"[PlayerBodySelector] engine fitted: {e.engineName}");
            }
            catch (Exception ex) { Debug.LogWarning("[PlayerBodySelector] engine swap skipped: " + ex.Message); }
        }

        static void Set(object target, string name, object value)
        {
            var t = target.GetType();
            var f = t.GetField(name, Flags);
            if (f != null) { f.SetValue(target, Convert(value, f.FieldType)); return; }
            var p = t.GetProperty(name, Flags);
            if (p != null && p.CanWrite) p.SetValue(target, Convert(value, p.PropertyType));
        }

        static object Convert(object v, Type to)
        {
            if (v == null || to.IsInstanceOfType(v)) return v;
            if (to.IsEnum) return Enum.ToObject(to, System.Convert.ToInt32(v));
            return System.Convert.ChangeType(v, to);
        }
    }
}
