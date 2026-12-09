using System.Reflection;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Put this on the player's car. At startup it tells MVC's Vehicle Manager that this car is
    /// the player vehicle (the same calls MVC's demo uses: autoRefreshPlayer = false,
    /// PlayerTarget = vehicle, RefreshPlayer()).
    /// MVC ships as a DLL, so the manager and vehicle are found by their members via reflection
    /// instead of by class name — this compiles no matter which namespace MVC uses.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class SetPlayerVehicle : MonoBehaviour
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        void Start()
        {
            Component vehicle = FindVehicle();
            if (vehicle == null)
            {
                Debug.LogError("[SetPlayerVehicle] No MVC 'Vehicle' component found on this car.");
                return;
            }

            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                var type = mb.GetType();
                var target = type.GetProperty("PlayerTarget", Flags);
                var refresh = type.GetMethod("RefreshPlayer", Flags, null, System.Type.EmptyTypes, null);
                if (target == null || !target.CanWrite || refresh == null) continue;

                SetBool(mb, type, "autoRefreshPlayer", false);
                target.SetValue(mb, vehicle);
                refresh.Invoke(mb, null);
                Dev.Log($"[SetPlayerVehicle] Player vehicle set to '{name}'.");
                return;
            }

            Debug.LogError("[SetPlayerVehicle] Couldn't find MVC's Vehicle Manager (on _GameController).");
        }

        Component FindVehicle()
        {
            foreach (var c in GetComponents<MonoBehaviour>())
                if (c != null && c.GetType().Name == "Vehicle") return c;
            return null;
        }

        static void SetBool(object obj, System.Type type, string member, bool value)
        {
            var field = type.GetField(member, Flags);
            if (field != null && field.FieldType == typeof(bool)) { field.SetValue(obj, value); return; }
            var prop = type.GetProperty(member, Flags);
            if (prop != null && prop.CanWrite && prop.PropertyType == typeof(bool)) prop.SetValue(obj, value);
        }
    }
}
