using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Racing.EditorTools
{
    /// <summary>Racing → Build Windows Game: builds every scene in the build list to Builds/SamuraiSprint.</summary>
    public static class StandaloneBuild
    {
        [MenuItem("Racing/Build Windows Game (.exe)")]
        public static void BuildWindows()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) { EditorUtility.DisplayDialog("Racing", "No scenes in the build list: run Racing → Build Whole Game first.", "OK"); return; }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "SamuraiSprint"));
            Directory.CreateDirectory(dir);
            PlayerSettings.productName = "Samurai Sprint";
            PlayerSettings.companyName = "KBphenom Productions";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.runInBackground = true;

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(dir, "SamuraiSprint.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var sum = report.summary;
            string msg = sum.result == BuildResult.Succeeded
                ? $"Built in {sum.totalTime.TotalMinutes:0.0} min, {sum.totalSize / (1024f * 1024f):0} MB:\n{options.locationPathName}"
                : $"Build {sum.result}: {sum.totalErrors} error(s). See the Console.";
            Debug.Log("[StandaloneBuild] " + msg);
            Debug.Log("[StandaloneBuild] scenes: " + string.Join(", ", scenes));
            EditorUtility.DisplayDialog("Racing", msg, "OK");
            if (sum.result == BuildResult.Succeeded) EditorUtility.RevealInFinder(options.locationPathName);
        }
    }
}
