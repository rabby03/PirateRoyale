using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PirateRoyale.EditorTools
{
    /// <summary>Menu PirateRoyale/Build Android APK — all architectures (ARMv7/ARM64/x86/x86_64; x86_64 needed for Waydroid/emulators) APK at project root.</summary>
    public static class BuildApk
    {
        [MenuItem("PirateRoyale/Build Android APK")]
        public static void BuildAndroidApk()
        {
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.All;
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) scenes = new[] { "Assets/PirateRoyale/Scenes/Main.unity" };
            var outPath = Path.GetFullPath("PirateRoayale.apk");
            Debug.Log($"[PirateRoyale] Building Android APK -> {outPath} scenes=[{string.Join(", ", scenes)}]");
            var report = BuildPipeline.BuildPlayer(scenes, outPath, BuildTarget.Android, BuildOptions.None);
            Debug.Log($"[PirateRoyale] APK build result={report.summary.result} errors={report.summary.totalErrors} size={report.summary.totalSize}");
            if (Application.isBatchMode)
                EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }
    }
}
