using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Racing
{
    /// <summary>
    /// Reads live engine data (RPM, rev range, gear, throttle) from an MVC Vehicle.
    /// MVC ships as a compiled DLL, so its members are located once by name with a breadth-first
    /// search over its object graph, and the resulting member chains are cached and re-read cheaply.
    /// Anything not found falls back gracefully (keyboard/gamepad for throttle, defaults for ranges).
    /// </summary>
    public class MvcBridge
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        readonly object root;
        readonly MemberInfo[] rpmPath, maxPath, redlinePath, idlePath, gearPath, throttlePath;

        public bool HasRpm => rpmPath != null;

        MvcBridge(object vehicle)
        {
            root = vehicle;
            rpmPath = Find(vehicle, typeof(float), "RPM", "engineRPM", "EngineRPM", "CurrentRPM");
            maxPath = Find(vehicle, typeof(float), "MaximumRPM", "OverRevRPM", "maximumRPM");
            redlinePath = Find(vehicle, typeof(float), "RedlineRPM", "redlineRPM");
            idlePath = Find(vehicle, typeof(float), "MinimumRPM", "minimumRPM");
            gearPath = Find(vehicle, typeof(string), "CurrentGearToString", "GearText");
            throttlePath = Find(vehicle, typeof(float), "FuelPedal", "RawFuel");

            Dev.Log($"[MvcBridge] RPM:{Describe(rpmPath)}  Max:{Describe(maxPath)}  Redline:{Describe(redlinePath)}  " +
                      $"Idle:{Describe(idlePath)}  Gear:{Describe(gearPath)}  Throttle:{Describe(throttlePath)}");
        }

        /// <summary>Creates a bridge for the MVC Vehicle on this car, or null if there is none.</summary>
        public static MvcBridge For(GameObject car)
        {
            if (car == null) return null;
            foreach (var mb in car.GetComponents<MonoBehaviour>())
                if (mb != null && mb.GetType().Name == "Vehicle")
                    return new MvcBridge(mb);
            return null;
        }

        // reflection reads are cached for the frame: several scripts ask for the same values every frame
        int rpmFrame = -1, rangeFrame = -1, gearFrame = -1;
        float rpmCache, maxCache, redCache, idleCache;
        string gearCache = "";

        public float Rpm
        {
            get
            {
                if (rpmFrame != Time.frameCount) { rpmFrame = Time.frameCount; rpmCache = Read(rpmPath, 0f); }
                return rpmCache;
            }
        }

        /// <summary>Rev range changes only when the engine is swapped, so it's re-read at most every 30 frames.</summary>
        void Range()
        {
            if (rangeFrame >= 0 && Time.frameCount - rangeFrame < 30) return;
            rangeFrame = Time.frameCount;
            float red = Read(redlinePath, 0f), max = Read(maxPath, 0f), idle = Read(idlePath, 0f);
            maxCache = max > 1000f ? max : Mathf.Max((red > 1000f ? red : 7000f) * 1.1f, 7000f);
            redCache = red > 1000f ? red : maxCache * 0.88f;
            idleCache = idle > 100f ? idle : 900f;
        }

        public float MaxRpm { get { Range(); return maxCache; } }
        public float RedlineRpm { get { Range(); return redCache; } }
        public float IdleRpm { get { Range(); return idleCache; } }

        public string Gear
        {
            get
            {
                if (gearPath == null) return "";
                if (gearFrame != Time.frameCount)
                {
                    gearFrame = Time.frameCount;
                    try { gearCache = Get(gearPath) as string ?? ""; } catch { gearCache = ""; }
                }
                return gearCache;
            }
        }

        /// <summary>Throttle 0..1 from MVC if available, otherwise straight from the keyboard/gamepad.</summary>
        public float Throttle
        {
            get
            {
                // MVC can hold its pedal at 0 while the car is held on the grid, so also read the device
                float v = throttlePath != null ? Read(throttlePath, 0f) : 0f;
                return Mathf.Max(Mathf.Clamp01(v), RawThrottle());
            }
        }

        // ------------------------------------------------------------------ control (method calls)

        readonly Dictionary<string, (object target, MethodInfo method)> methodCache = new Dictionary<string, (object, MethodInfo)>();

        /// <summary>
        /// Calls an MVC method by name (e.g. "SetFuelPedal", "RequestGearShiftToNeutral") on the
        /// vehicle or on whichever of its parts declares it. Returns false if no such method exists.
        /// </summary>
        public bool Call(string method, params object[] args)
        {
            if (!methodCache.TryGetValue(method, out var hit))
            {
                hit = FindMethod(root, method, args.Length);
                methodCache[method] = hit;
                Dev.Log($"[MvcBridge] method {method}: {(hit.method != null ? hit.target.GetType().Name + "." + hit.method.Name : "not found")}");
            }
            if (hit.method == null) return false;
            var ps = hit.method.GetParameters();
            if (ps.Length > args.Length)
            {
                // pad extra parameters with their defaults (e.g. an optional "smooth" flag)
                var full = new object[ps.Length];
                for (int k = 0; k < ps.Length; k++)
                    full[k] = k < args.Length ? args[k]
                            : ps[k].HasDefaultValue ? ps[k].DefaultValue
                            : ps[k].ParameterType.IsValueType ? Activator.CreateInstance(ps[k].ParameterType) : null;
                args = full;
            }
            try { hit.method.Invoke(hit.target, args); return true; }
            catch (Exception e) { Debug.LogWarning($"[MvcBridge] {method} failed: {e.InnerException?.Message ?? e.Message}"); return false; }
        }

        /// <summary>Puts the gearbox in neutral and holds the fuel pedal, so the engine can be revved on the grid.</summary>
        public void HoldInNeutral(float throttle)
        {
            Call("RequestGearShiftToNeutral");
            SetFuel(throttle);
        }

        /// <summary>Overrides MVC's brake pedal (0..1) for this frame.</summary>
        public void SetBrake(float brake) => Call("SetBrakePedal", Mathf.Clamp01(brake));

        /// <summary>Overrides MVC's fuel pedal (0..1) for this frame.</summary>
        public void SetFuel(float throttle)
        {
            float t = Mathf.Clamp01(throttle);
            if (!Call("SetFuelPedal", t))
            {
                // no setter method: write the pedal value directly
                if (!fuelLookupDone)
                {
                    fuelLookupDone = true;
                    foreach (string n in new[] { "FuelPedal", "fuelPedal", "rawFuel", "RawFuel", "fuel" })
                    {
                        fuelTarget = FindOwner(root, n, 3);
                        if (fuelTarget.owner != null) break;
                    }
                    Dev.Log($"[MvcBridge] fuel pedal write: {(fuelTarget.owner != null ? fuelTarget.owner.GetType().Name + "." + fuelTarget.member.Name : "not found")}");
                }
                if (fuelTarget.owner != null)
                {
                    try
                    {
                        if (fuelTarget.member is FieldInfo f) f.SetValue(fuelTarget.owner, t);
                        else ((PropertyInfo)fuelTarget.member).SetValue(fuelTarget.owner, t);
                    }
                    catch { fuelTarget = (null, null); }
                }
            }
        }

        bool fuelLookupDone;
        (object owner, MemberInfo member) fuelTarget;

        /// <summary>Engages first/drive at the start.</summary>
        public void EngageDrive()
        {
            if (!Call("RequestGearShiftToForward")) Call("RequestGearShiftUp");
        }

        /// <summary>
        /// Scales float settings (e.g. "shiftDelay", "clutchInDelay") wherever MVC keeps them.
        /// The stock values are remembered so scaling is always relative to the original.
        /// </summary>
        public void ScaleSetting(string name, float factor)
        {
            var (owner, member) = FindOwner(root, name, 3);
            if (owner == null) { Dev.Log($"[MvcBridge] setting {name}: not found"); return; }
            string key = name;
            float stock;
            if (!stockValues.TryGetValue(key, out stock))
            {
                stock = member is FieldInfo f0 ? (float)f0.GetValue(owner) : (float)((PropertyInfo)member).GetValue(owner);
                stockValues[key] = stock;
            }
            float v = stock * factor;
            try
            {
                if (member is FieldInfo f) f.SetValue(owner, v);
                else ((PropertyInfo)member).SetValue(owner, v);
                Dev.Log($"[MvcBridge] {owner.GetType().Name}.{member.Name}: {stock:0.###} -> {v:0.###}");
            }
            catch (Exception e) { Debug.LogWarning($"[MvcBridge] could not set {name}: {e.Message}"); }
        }

        readonly Dictionary<string, float> stockValues = new Dictionary<string, float>();

        static (object, MethodInfo) FindMethod(object start, string name, int argCount)
        {
            var queue = new Queue<(object obj, int depth)>();
            var seen = new HashSet<object>();
            queue.Enqueue((start, 0));
            while (queue.Count > 0)
            {
                var (obj, depth) = queue.Dequeue();
                if (obj == null || !seen.Add(obj)) continue;
                MethodInfo loose = null;
                foreach (var m in obj.GetType().GetMethods(Flags))
                {
                    if (m.Name != name || m.IsStatic) continue;
                    int pc = m.GetParameters().Length;
                    if (pc == argCount) return (obj, m);
                    if (pc > argCount && loose == null) loose = m;
                }
                if (loose != null) return (obj, loose);
                if (depth >= 2) continue;
                foreach (var child in Children(obj, start)) queue.Enqueue((child, depth + 1));
            }
            return (null, null);
        }

        static (object owner, MemberInfo member) FindOwner(object start, string name, int maxDepth)
        {
            var queue = new Queue<(object obj, int depth)>();
            var seen = new HashSet<object>();
            queue.Enqueue((start, 0));
            while (queue.Count > 0)
            {
                var (obj, depth) = queue.Dequeue();
                if (obj == null || !seen.Add(obj)) continue;
                var t = obj.GetType();
                var field = t.GetField(name, Flags);
                if (field != null && field.FieldType == typeof(float)) return (obj, field);
                var prop = SafeProperty(t, name);
                if (prop != null && prop.PropertyType == typeof(float) && prop.CanWrite && prop.CanRead) return (obj, prop);
                if (depth >= maxDepth) continue;
                foreach (var child in Children(obj, start)) queue.Enqueue((child, depth + 1));
            }
            return (null, null);
        }

        static IEnumerable<object> Children(object obj, object start)
        {
            var asm = start.GetType().Assembly;
            foreach (var f in obj.GetType().GetFields(Flags))
            {
                var ft = f.FieldType;
                if (ft.IsPrimitive || ft == typeof(string) || ft.IsEnum || ft.Assembly != asm || ft.IsArray) continue;
                object v = null;
                try { v = f.GetValue(obj); } catch { }
                if (v != null && !(v is UnityEngine.Object)) yield return v;
            }
            foreach (var p in obj.GetType().GetProperties(Flags))
            {
                var pt = p.PropertyType;
                if (!p.CanRead || p.GetIndexParameters().Length > 0) continue;
                if (pt.IsPrimitive || pt == typeof(string) || pt.IsEnum || pt.Assembly != asm || pt.IsArray) continue;
                object v = null;
                try { v = p.GetValue(obj); } catch { }
                if (v != null && !(v is UnityEngine.Object)) yield return v;
            }
        }

        public static float RawThrottle()
        {
            float t = 0f;
            var kb = Keyboard.current;
            if (kb != null && (kb.upArrowKey.isPressed || kb.wKey.isPressed)) t = 1f;
            var pad = Gamepad.current;
            if (pad != null) t = Mathf.Max(t, pad.rightTrigger.ReadValue());
            return t;
        }

        // ------------------------------------------------------------------ reflection helpers

        float Read(MemberInfo[] path, float fallback)
        {
            if (path == null) return fallback;
            try
            {
                object v = Get(path);
                return v is float f ? f : fallback;
            }
            catch { return fallback; }
        }

        object Get(MemberInfo[] path)
        {
            object cur = root;
            foreach (var m in path)
            {
                if (cur == null) return null;
                cur = m is PropertyInfo p ? p.GetValue(cur) : ((FieldInfo)m).GetValue(cur);
            }
            return cur;
        }

        static string Describe(MemberInfo[] path)
        {
            if (path == null) return "—";
            var names = new string[path.Length];
            for (int i = 0; i < path.Length; i++) names[i] = path[i].Name;
            return string.Join(".", names);
        }

        /// <summary>Breadth-first search (depth ≤ 3, MVC types only) for a member with one of the names.</summary>
        static MemberInfo[] Find(object start, Type wanted, params string[] names)
        {
            var queue = new Queue<(Type type, List<MemberInfo> path)>();
            var seen = new HashSet<Type>();
            queue.Enqueue((start.GetType(), new List<MemberInfo>()));

            while (queue.Count > 0)
            {
                var (type, path) = queue.Dequeue();
                if (!seen.Add(type) || path.Count > 3) continue;

                foreach (string n in names)
                {
                    var prop = SafeProperty(type, n);
                    if (prop != null && prop.PropertyType == wanted && prop.GetIndexParameters().Length == 0)
                        return Append(path, prop);
                    var field = type.GetField(n, Flags);
                    if (field != null && field.FieldType == wanted)
                        return Append(path, field);
                }

                foreach (var m in type.GetMembers(Flags))
                {
                    Type mt = m is PropertyInfo p && p.GetIndexParameters().Length == 0 && p.CanRead ? p.PropertyType
                            : m is FieldInfo f ? f.FieldType : null;
                    if (mt == null || mt.IsPrimitive || mt == typeof(string)) continue;
                    if (mt.Assembly != start.GetType().Assembly) continue;   // only walk MVC's own types
                    var next = new List<MemberInfo>(path) { m };
                    queue.Enqueue((mt, next));
                }
            }
            return null;
        }

        static PropertyInfo SafeProperty(Type t, string name)
        {
            try { return t.GetProperty(name, Flags); }
            catch (AmbiguousMatchException) { return null; }
        }

        static MemberInfo[] Append(List<MemberInfo> path, MemberInfo m)
        {
            var list = new List<MemberInfo>(path) { m };
            return list.ToArray();
        }
    }
}
