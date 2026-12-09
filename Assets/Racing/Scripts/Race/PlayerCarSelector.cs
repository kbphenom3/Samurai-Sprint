using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Racing
{
    /// <summary>
    /// Swaps in the car chosen in the garage. Every race scene is built with the default car
    /// ("PlayerCar") plus an inactive, fully set-up copy of each other car. Before anything else
    /// wakes up, this moves the chosen copy onto the grid, points every scene reference that used
    /// the default car (race controller, camera, minimap, ...) at the chosen one, and removes the rest.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public class PlayerCarSelector : MonoBehaviour
    {
        [SerializeField] GameObject defaultCar;
        [SerializeField] string[] ids = Array.Empty<string>();
        [SerializeField] GameObject[] cars = Array.Empty<GameObject>();

        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        void Awake()
        {
            string want = CarCatalog.Current;
            GameObject chosen = null;
            for (int i = 0; i < ids.Length && i < cars.Length; i++)
                if (ids[i] == want) chosen = cars[i];

            if (chosen != null && defaultCar != null)
            {
                chosen.transform.SetPositionAndRotation(defaultCar.transform.position, defaultCar.transform.rotation);
                chosen.name = defaultCar.name;
                Rewire(defaultCar, chosen);
                defaultCar.SetActive(false);
                Destroy(defaultCar);
                chosen.SetActive(true);
            }
            foreach (var c in cars)
                if (c != null && c != chosen) Destroy(c);
        }

        // ------------------------------------------------------------------ reference swap

        static int swapped;

        static void Rewire(GameObject from, GameObject to)
        {
            swapped = 0;
            var all = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var mb in all)
            {
                if (mb == null || Under(mb.transform, from.transform) || Under(mb.transform, to.transform)) continue;
                for (var t = mb.GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                {
                    foreach (var f in t.GetFields(Fields))
                    {
                        try { RewireField(mb, f, from, to); }
                        catch (Exception e) { Debug.LogWarning($"[PlayerCarSelector] {mb.GetType().Name}.{f.Name}: {e.Message}"); }
                    }
                }
            }
            Debug.Log($"[PlayerCarSelector] {from.name} -> {to.name}: scanned {all.Length} scripts, re-pointed {swapped} references");
        }

        static void RewireField(object owner, FieldInfo f, GameObject from, GameObject to)
        {
            var ft = f.FieldType;
            if (typeof(Object).IsAssignableFrom(ft))
            {
                var v = f.GetValue(owner) as Object;
                var m = Map(v, from, to, ft);
                if (!ReferenceEquals(m, v)) { f.SetValue(owner, m); swapped++; }
            }
            else if (ft.IsArray && typeof(Object).IsAssignableFrom(ft.GetElementType()))
            {
                if (f.GetValue(owner) is Array arr)
                    for (int i = 0; i < arr.Length; i++)
                    {
                        var v = arr.GetValue(i) as Object;
                        var m = Map(v, from, to, ft.GetElementType());
                        if (!ReferenceEquals(m, v)) arr.SetValue(m, i);
                    }
            }
            else if (ft.IsGenericType && typeof(IList).IsAssignableFrom(ft) &&
                     typeof(Object).IsAssignableFrom(ft.GetGenericArguments()[0]))
            {
                if (f.GetValue(owner) is IList list)
                    for (int i = 0; i < list.Count; i++)
                    {
                        var v = list[i] as Object;
                        var m = Map(v, from, to, ft.GetGenericArguments()[0]);
                        if (!ReferenceEquals(m, v)) list[i] = m;
                    }
            }
        }

        static Object Map(Object v, GameObject from, GameObject to, Type wanted)
        {
            if (v == null) return v;
            Transform src = v is GameObject g ? g.transform : v is Component c ? c.transform : null;
            if (src == null || !Under(src, from.transform)) return v;

            Transform dst = src == from.transform ? to.transform : FindByPath(to.transform, PathFrom(from.transform, src)) ?? to.transform;
            if (v is GameObject) return dst.gameObject;
            if (v is Transform) return dst;
            var type = v.GetType();
            Object r = dst.GetComponent(type);
            if (r == null) r = to.GetComponentInChildren(type, true);
            return r != null && wanted.IsInstanceOfType(r) ? r : v;
        }

        static bool Under(Transform t, Transform root)
        {
            for (; t != null; t = t.parent) if (t == root) return true;
            return false;
        }

        static string PathFrom(Transform root, Transform t)
        {
            string p = "";
            for (; t != null && t != root; t = t.parent) p = p.Length == 0 ? t.name : t.name + "/" + p;
            return p;
        }

        static Transform FindByPath(Transform root, string path) => string.IsNullOrEmpty(path) ? root : root.Find(path);
    }
}
