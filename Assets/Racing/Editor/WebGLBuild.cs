using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Racing.EditorTools
{
    /// <summary>
    /// Racing → Build Web Game (WebGL): the browser build for the CS 458 showcase, in
    /// Builds/SamuraiSprint-WebGL (index.html + Build/ + TemplateData/). Gzip with the decompression
    /// fallback, so it runs from any plain web server or Unity's Build and Run without special headers.
    /// </summary>
    public static class WebGLBuild
    {
        [MenuItem("Racing/Build Web Game (WebGL)")]
        public static void Build()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) { EditorUtility.DisplayDialog("Racing", "No scenes in the build list: run Racing → Build Whole Game first.", "OK"); return; }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "SamuraiSprint-WebGL"));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            string oldCompany = PlayerSettings.companyName;
            PlayerSettings.productName = "Samurai Sprint";
            PlayerSettings.companyName = "Samurai Sprint";   // anonymous for the public showcase
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.initialMemorySize = 512;
            PlayerSettings.WebGL.maximumMemorySize = 4096;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Minimal);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = dir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            PlayerSettings.companyName = oldCompany;
            var sum = report.summary;
            string msg = sum.result == BuildResult.Succeeded
                ? $"Built in {sum.totalTime.TotalMinutes:0.0} min, {sum.totalSize / (1024f * 1024f):0} MB:\n{dir}"
                : $"Build {sum.result}: {sum.totalErrors} error(s). See the Console.";
            Debug.Log("[WebGLBuild] " + msg);
            File.WriteAllText(Path.Combine(dir, "..", "webgl_build_result.txt"), msg + "\n");
            EditorUtility.DisplayDialog("Racing", msg, "OK");
        }
    }
}
