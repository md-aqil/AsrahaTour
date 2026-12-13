using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using GaussianSplatting.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace AsrahaTour.Editor
{
    /// <summary>
    /// Adds Unity Tools menu workflows for importing and optimizing .ply / .spz Gaussian Splat
    /// files into StreamingAssets and spawning a ready-to-render GaussianSplatRenderer object.
    /// </summary>
    public static class GaussianSplatImportTool
    {
        private const string StreamingSplatsFolder = "Assets/StreamingAssets/Splats";
        private const string CollisionModelsFolder = "Assets/AsrahaTour/Models/SplatCollision";

        [MenuItem("Tools/Gaussian Splats/Import Splat File (.ply / .spz)...", priority = 10)]
        public static void ImportSplatFile()
        {
            string sourcePath = PromptForSplatFile("Import Gaussian Splat (.ply or .spz)", "ply,spz");
            if (string.IsNullOrEmpty(sourcePath))
            {
                return;
            }

            string ext = Path.GetExtension(sourcePath).ToLowerInvariant();
            if (ext != ".ply" && ext != ".spz")
            {
                EditorUtility.DisplayDialog(
                    "Unsupported File",
                    "Please choose a .ply or .spz Gaussian Splat file.",
                    "OK");
                return;
            }

            if (ext == ".ply" && !ValidateSplatPly(sourcePath))
            {
                return;
            }

            Directory.CreateDirectory(StreamingSplatsFolder);
            string fileName = Path.GetFileName(sourcePath);
            string destPath = Path.Combine(StreamingSplatsFolder, fileName);
            if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(destPath), StringComparison.Ordinal))
            {
                File.Copy(sourcePath, destPath, true);
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string baseName = Path.GetFileNameWithoutExtension(fileName);
            GameObject go = SpawnSplatObject($"GaussianSplat_{baseName}", $"Splats/{fileName}", Vector3.one, 3);

            Debug.Log($"[GaussianSplatImportTool] Imported '{fileName}' into '{destPath}' and attached GaussianSplatRenderer on '{go.name}'.");
        }

        [MenuItem("Tools/Gaussian Splats/Optimize & Generate Collision (.ply -> .spz + .glb)...", priority = 15)]
        public static void OptimizeAndGenerateCollision()
        {
            string cliPath = ResolveSplatTransformPath();
            if (string.IsNullOrEmpty(cliPath))
            {
                EditorUtility.DisplayDialog(
                    "splat-transform Not Found",
                    "Could not find '@playcanvas/splat-transform'. Install it with:\n\nnpm install -g @playcanvas/splat-transform",
                    "OK");
                return;
            }

            string sourcePath = PromptForSplatFile("Select Raw Gaussian Splat (.ply) to Optimize", "ply");
            if (string.IsNullOrEmpty(sourcePath) || !ValidateSplatPly(sourcePath))
            {
                return;
            }

            int orientationChoice = EditorUtility.DisplayDialogComplex(
                "Coordinate Orientation",
                $"Optimize '{Path.GetFileName(sourcePath)}' to compressed .spz + walkable collision .glb?\n\n" +
                "Choose '-90 deg X' for Spirula / ARKit Z-Up captures.",
                "Rotate -90 deg X (Spirula)",
                "Cancel",
                "Keep Original Orientation");
            if (orientationChoice == 1)
            {
                return;
            }

            bool rotateZUpToYUp = orientationChoice == 0;
            string baseName = Path.GetFileNameWithoutExtension(sourcePath);
            string tempDir = Path.Combine(Path.GetTempPath(), "asraha_splat_opt_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                EditorUtility.DisplayProgressBar("Optimizing Gaussian Splat", "Running splat-transform (floater removal & adaptive decimation)...", 0.2f);
                string optPly = Path.Combine(tempDir, "opt.ply");
                string rotateFlag = rotateZUpToYUp ? "-r -90,0,0 " : string.Empty;
                if (!RunSplatTransform(cliPath, $"-w \"{sourcePath}\" \"{optPly}\" -N {rotateFlag}-F -H 1 --decimate-adaptive 220000", out string err))
                {
                    EditorUtility.DisplayDialog("splat-transform Failed", err, "OK");
                    return;
                }

                EditorUtility.DisplayProgressBar("Optimizing Gaussian Splat", "Compressing Morton-ordered .spz...", 0.55f);
                Directory.CreateDirectory(StreamingSplatsFolder);
                string spzDest = Path.Combine(StreamingSplatsFolder, baseName + ".spz");
                if (!RunSplatTransform(cliPath, $"-w \"{optPly}\" \"{spzDest}\" -m", out err))
                {
                    EditorUtility.DisplayDialog("SPZ Export Failed", err, "OK");
                    return;
                }

                EditorUtility.DisplayProgressBar("Optimizing Gaussian Splat", "Generating carved voxel collision mesh (.glb)...", 0.8f);
                Directory.CreateDirectory(CollisionModelsFolder);
                string voxelJson = Path.Combine(tempDir, "col.voxel.json");
                if (!RunSplatTransform(cliPath, $"-w \"{optPly}\" \"{voxelJson}\" --voxel-size 0.08 --voxel-opacity 0.12 --voxel-floor-fill --voxel-carve 1.6,0.2 --seed-pos 0,1.0,1.0 --collision-mesh smooth", out err))
                {
                    EditorUtility.DisplayDialog("Collision Mesh Export Failed", err, "OK");
                    return;
                }

                string generatedGlb = Path.Combine(tempDir, "col.collision.glb");
                string glbDest = Path.Combine(CollisionModelsFolder, baseName + "_collision.glb").Replace('\\', '/');
                if (!File.Exists(generatedGlb))
                {
                    EditorUtility.DisplayDialog("Collision Mesh Missing", $"Expected collision output at '{generatedGlb}'.", "OK");
                    return;
                }

                File.Copy(generatedGlb, glbDest, true);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

                GameObject splatGo = SpawnSplatObject($"GaussianSplat_{baseName}", $"Splats/{baseName}.spz", new Vector3(1f, -1f, 1f), 1);
                SpawnCollisionProxy(glbDest, $"{baseName}_CollisionProxy");
                Selection.activeGameObject = splatGo;

                long rawKb = new FileInfo(sourcePath).Length / 1024;
                long spzKb = new FileInfo(spzDest).Length / 1024;
                Debug.Log($"[GaussianSplatImportTool] Optimized '{baseName}' ({rawKb} KB PLY -> {spzKb} KB SPZ) + collision proxy '{glbDest}'.");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (Directory.Exists(tempDir))
                {
                    try { Directory.Delete(tempDir, true); } catch { }
                }
            }
        }

        [MenuItem("Tools/Gaussian Splats/Create Empty Splat Object", priority = 20)]
        public static void CreateEmptySplatObject()
        {
            SpawnSplatObject("GaussianSplatObject", string.Empty, Vector3.one, 3);
        }

        private static string PromptForSplatFile(string title, string extensions)
        {
            string sourcePath = EditorUtility.OpenFilePanelWithFilters(
                title,
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                new[] { "Gaussian Splat Files", extensions });
            return !string.IsNullOrEmpty(sourcePath) && File.Exists(sourcePath) ? sourcePath : null;
        }

        private static bool ValidateSplatPly(string sourcePath)
        {
            if (IsGaussianSplatPly(sourcePath, out string reason))
            {
                return true;
            }

            EditorUtility.DisplayDialog(
                "Not a Gaussian Splat PLY",
                $"{Path.GetFileName(sourcePath)} does not appear to be a 3D Gaussian Splat file:\n\n{reason}\n\n" +
                "Export a Gaussian Splat (.ply or .spz) from Spirula Studio / Luma / Postshot to use with UnityGaussianSplatting.",
                "OK");
            return false;
        }

        private static GameObject SpawnSplatObject(string objectName, string sourcePath, Vector3 localScale, int shOrder)
        {
            GameObject go = new GameObject(objectName);
            Undo.RegisterCreatedObjectUndo(go, "Create Gaussian Splat Object");
            go.transform.localScale = localScale;

            GaussianSplatRenderer renderer = go.AddComponent<GaussianSplatRenderer>();
            renderer.m_SHOrder = shOrder;
            if (!string.IsNullOrEmpty(sourcePath))
            {
                renderer.m_SourcePath = sourcePath;
                renderer.Reload();
            }

            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.FrameSelected();
            }

            if (!Application.isPlaying)
            {
                EditorSceneManager.MarkSceneDirty(go.scene);
            }

            return go;
        }

        private static void SpawnCollisionProxy(string glbAssetPath, string proxyName)
        {
            GameObject glbPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(glbAssetPath);
            if (glbPrefab == null)
            {
                Debug.LogWarning($"[GaussianSplatImportTool] Could not load collision GLB at '{glbAssetPath}'.");
                return;
            }

            GameObject proxy = (GameObject)PrefabUtility.InstantiatePrefab(glbPrefab);
            proxy.name = proxyName;
            Undo.RegisterCreatedObjectUndo(proxy, "Create Splat Collision Proxy");

            foreach (MeshRenderer mr in proxy.GetComponentsInChildren<MeshRenderer>(true))
            {
                mr.enabled = false;
            }

            foreach (MeshFilter mf in proxy.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null && mf.gameObject.GetComponent<MeshCollider>() == null)
                {
                    MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
            }

            if (!Application.isPlaying)
            {
                EditorSceneManager.MarkSceneDirty(proxy.scene);
            }
        }

        private static string ResolveSplatTransformPath()
        {
            string[] candidates =
            {
                "/opt/homebrew/bin/splat-transform",
                "/usr/local/bin/splat-transform"
            };
            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            string envPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string dir in envPath.Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                string full = Path.Combine(dir.Trim(), "splat-transform");
                if (File.Exists(full))
                {
                    return full;
                }
            }

            return null;
        }

        private static bool RunSplatTransform(string cliPath, string arguments, out string errorOutput)
        {
            string currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = cliPath,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.EnvironmentVariables["PATH"] = $"/opt/homebrew/bin:/usr/local/bin:{currentPath}";

            using Process proc = Process.Start(psi);
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();

            if (proc.ExitCode == 0)
            {
                errorOutput = null;
                return true;
            }

            errorOutput = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
            Debug.LogError($"[GaussianSplatImportTool] splat-transform failed (exit {proc.ExitCode}): {errorOutput}");
            return false;
        }

        private static bool IsGaussianSplatPly(string path, out string reason)
        {
            using FileStream fs = File.OpenRead(path);
            StringBuilder header = new StringBuilder(1024);
            int b;
            while ((b = fs.ReadByte()) >= 0 && header.Length < 16384)
            {
                header.Append((char)b);
                if (header.Length >= 10 && header.ToString(header.Length - 10, 10) == "end_header")
                {
                    break;
                }
            }

            string text = header.ToString();
            if (!text.StartsWith("ply", StringComparison.Ordinal))
            {
                reason = "Missing 'ply' file header.";
                return false;
            }

            bool hasFaces = text.Contains("element face");
            bool hasOpacity = text.Contains("opacity");
            bool hasScale = text.Contains("scale_0");
            bool hasDc = text.Contains("f_dc_0");

            if (hasFaces && !hasOpacity && !hasScale)
            {
                reason = "This .ply contains polygon faces without Gaussian Splat properties (opacity, scale_0, f_dc_0).";
                return false;
            }

            if (!hasOpacity && !hasScale && !hasDc)
            {
                reason = "Missing Gaussian Splat attributes (f_dc_0, opacity, scale_0).";
                return false;
            }

            reason = null;
            return true;
        }
    }
}
