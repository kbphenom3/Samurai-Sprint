using UnityEngine;
using UnityEngine.SceneManagement;

namespace Racing
{
    public static class SceneLoader
    {
        public static void Load(string sceneName)
        {
            Time.timeScale = 1f;
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"[SceneLoader] Scene '{sceneName}' is not in File > Build Profiles > Scene List.");
                return;
            }
            if (!LoadingScreen.TryLoad(sceneName)) SceneManager.LoadScene(sceneName);
        }

        public static void ReloadActive()
        {
            Load(SceneManager.GetActiveScene().name);
        }
    }
}
