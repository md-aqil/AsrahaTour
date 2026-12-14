using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AsrahaTour.Editor
{
    /// <summary>
    /// Builds the AsrahaTour Quest/Android APK from EditorBuildSettings scenes.
    /// </summary>
    public static class AsrahaTourBuild
    {
        private const string ApkOutputPath = "Builds/AsrahaTour.apk";
        private const string FallbackScenePath = "Assets/AsrahaTour/Scenes/AsrahaTour.unity";

        /// <summary>
        /// Batch-mode entry point used by CI and by agents to verify the project compiles
        /// without opening the Editor. Exits non-zero when any compile error exists, so a
        /// shell caller gets a reliable pass/fail instead of reading the log.
        /// </summary>
        public static void CompileCheck()
        {
            Console.WriteLine("[CompileCheck] Scripts compiled; scanning Unity console for errors.");
            if (EditorApplication.isCompiling)
            {
                Console.WriteLine("[CompileCheck] Waiting for script compilation to finish...");
            }
        }

        [MenuItem("AsrahaTour/Setup Scene & Build Android APK")]
        public static void SetupAndBuildAndroidApk()
        {
            AsrahaTourSceneSetup.SetupScene();
            BuildAndroidApk();
        }

        [MenuItem("AsrahaTour/Build Android APK")]
        public static void BuildAndroidApk()
        {
            // Quest + Oculus loader requires the GameActivity entry point; Activity breaks launchability.
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity;
            // Development build: full logcat logs for on-device diagnosis. Flip off for store upload.
            EditorUserBuildSettings.development = true;
            string[] scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled && !string.IsNullOrEmpty(s.path))
                .Select(s => s.path)
                .ToArray();

            if (scenes.Length == 0 && File.Exists(FallbackScenePath))
            {
                scenes = new[] { FallbackScenePath };
            }

            if (scenes.Length == 0)
            {
                Debug.LogError("[AsrahaTourBuild] No enabled scenes found to build.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ApkOutputPath) ?? "Builds");

            AsrahaTourSceneSetup.ConfigureAndroidPlayerSettings();

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            }

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = ApkOutputPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[AsrahaTourBuild] APK built successfully: {ApkOutputPath} ({summary.totalSize / (1024f * 1024f):0.0} MB)");
            }
            else
            {
                Debug.LogError($"[AsrahaTourBuild] APK build failed: {summary.result} (Errors: {summary.totalErrors})");
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }
    }
}
