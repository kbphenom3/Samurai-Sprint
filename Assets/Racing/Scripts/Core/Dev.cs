using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Diagnostic logging (MVC bridge lookups, launch rpm, etc.). Off by default so the console and
    /// the player log stay clean; flip Verbose on (e.g. from a debug script) when tuning.
    /// Real problems still use Debug.LogWarning / LogError directly.
    /// </summary>
    public static class Dev
    {
        public static bool Verbose = false;

        public static void Log(string message)
        {
            if (Verbose) Debug.Log(message);
        }
    }
}
