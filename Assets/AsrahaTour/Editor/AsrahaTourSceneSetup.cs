using System.Collections.Generic;
using AsrahaTour.VR;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace AsrahaTour.Editor
{
    /// <summary>
    /// Builds and wires the standalone AsrahaTour VR scene from the template sky/world,
    /// jet flyer, and imported Asraha village 3D scan, scaling bounds to the model area.
    /// </summary>
    public static class AsrahaTourSceneSetup
    {
        private const string SourceScenePath = "Assets/IRONHEADGames/Scenes/GameScene_VR_UIInteractions.unity";
        private const string TargetScenePath = "Assets/AsrahaTour/Scenes/AsrahaTour.unity";
        private const string VillageObjPath = "Assets/AsrahaTour/Models/VillageScan/AsrahaVillageScan.obj";
        private const string VillageGlbPath = "Assets/AsrahaTour/Models/VillageScan/village_scan.glb";
        private const string VillageScanFolder = "Assets/AsrahaTour/Models/VillageScan";
        private const float GlbVillageGroundLiftY = 4.45f;
        private const string NerfPlyPath = "Assets/AsrahaTour/Models/NerfCapture/scene-mesh.ply";
        private const string TexturedGlbPath = "Assets/AsrahaTour/Models/TexturedCapture/textured_mesh_glb.glb";
        private const string SplatSpzRelativePath = "Splats/splat.spz";
        private const string SplatSpzStreamingFile = "Assets/StreamingAssets/Splats/splat.spz";
        private const string SplatCollisionGlbPath = "Assets/AsrahaTour/Models/SplatCollision/splat_collision.glb";
        private const string SplatRelativePath = "Splats/splat.ply";
        private const string SplatStreamingFile = "Assets/StreamingAssets/Splats/splat.ply";
        private const string FloorMapMeshPath = "Assets/AsrahaTour/Models/WalkableFloorMap.asset";
        private const string HorizonSkirtMeshPath = "Assets/AsrahaTour/Models/HorizonSkirtMesh.asset";
        private const string HorizonSkirtMaterialPath = "Assets/AsrahaTour/Materials/HorizonSkirtMat.mat";
        private const string WaypointBeaconMaterialPath = "Assets/AsrahaTour/Materials/WaypointBeaconMat.mat";
        private const string FontAssetPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private const string StartOrbMaterialPath = "Assets/IRONHEADGames/Materials/StartOrbGold.mat";
        private const string SkyboxTexturePath = "Assets/IRONHEADGames/Textures/Skybox/HarryPotter_Skybox.png";
        private const string VrSkyboxMaterialPath = "Assets/AsrahaTour/Materials/AsrahaSkyboxVR.mat";
        private static readonly Vector3 VillageStartXZ = new Vector3(-0.5f, 0f, -8.0f);
        private static readonly Vector3 PlayableVillageMin = new Vector3(-12.5f, -0.55f, -19.5f);
        private static readonly Vector3 PlayableVillageMax = new Vector3(13.5f, 7.5f, 21.5f);

        private static readonly string[] ExtraSceneObjectsToRemove =
        {
            "_STADIUM",
            "BeaterBat",
            "Bludger",
            "Canvas",
            "!ftraceLightmaps",
            "PostProcessVolume"
        };

        [InitializeOnLoadMethod]
        private static void AutoSetupIfMissing()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;

                if (!System.IO.File.Exists(TargetScenePath))
                {
                    SetupScene();
                    return;
                }

                Scene activeScene = EditorSceneManager.GetActiveScene();
                bool hasSplatMode = System.IO.File.Exists(SplatSpzStreamingFile) || System.IO.File.Exists(SplatStreamingFile);
                bool hasGlbVillage = System.IO.File.Exists(VillageGlbPath);
                bool hasLegacyAssets = System.IO.File.Exists(VillageObjPath) && (System.IO.File.Exists(NerfPlyPath) || System.IO.File.Exists(TexturedGlbPath));
                bool needsSetup = HasLegacyExtraObjects(activeScene) || GameObject.Find("WalkableFloorMap") == null;
                if (hasSplatMode)
                {
                    needsSetup |= GameObject.Find("AsrahaTourSplat") == null
                                  || GameObject.Find("AsrahaVillageScan") != null
                                  || GameObject.Find("AsrahaNerfCapture") != null
                                  || GameObject.Find("AsrahaTexturedGlbCapture") != null;
                }
                else if (hasGlbVillage)
                {
                    needsSetup |= GameObject.Find("AsrahaVillageScan") == null
                                  || GameObject.Find("VillagePerimeterBounds") == null
                                  || GameObject.Find("AsrahaTourSplat") != null;
                }
                else if (hasLegacyAssets)
                {
                    needsSetup |= GameObject.Find("AsrahaNerfCapture") == null
                                  || GameObject.Find("AsrahaTexturedGlbCapture") == null;
                }
                else
                {
                    needsSetup |= GameObject.Find("AsrahaTourSplat") != null
                                  || GameObject.Find("SplatCollisionProxy") != null;
                }

                if (activeScene.path == TargetScenePath && needsSetup)
                {
                    SetupScene();
                }
            };
        }

        private static bool HasLegacyExtraObjects(Scene scene)
        {
            if (!scene.IsValid()) return false;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int r = 0; r < roots.Length; r++)
            {
                for (int i = 0; i < ExtraSceneObjectsToRemove.Length; i++)
                {
                    if (roots[r].name == ExtraSceneObjectsToRemove[i]) return true;
                }
            }
            return false;
        }

        [MenuItem("AsrahaTour/Setup Asraha Tour Scene")]
        public static void SetupScene()
        {
            EnsureDirectory("Assets/AsrahaTour/Scenes");

            if (!System.IO.File.Exists(TargetScenePath) && !AssetDatabase.CopyAsset(SourceScenePath, TargetScenePath))
            {
                Debug.LogError($"[AsrahaTourSceneSetup] Failed to copy {SourceScenePath} to {TargetScenePath}.");
                return;
            }

            ConfigureVillageModelImport();
            ConfigureSkyboxAndShadersForVR();
            AsrahaTourAudioBuilder.EnsureAudioAssets();
            AssetDatabase.Refresh();

            Scene scene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);

            int interactableLayer = LayerMask.NameToLayer("Interactable");
            if (interactableLayer < 0) interactableLayer = 6;
            InteractionLayerMask interactableMask = InteractionLayerMask.GetMask("Interactable");
            XRInteractionManager interactionManager = Object.FindAnyObjectByType<XRInteractionManager>();

            TourVillageFit villageFit;
            bool hasSplatMode = System.IO.File.Exists(SplatSpzStreamingFile) || System.IO.File.Exists(SplatStreamingFile);
            bool hasGlbVillage = System.IO.File.Exists(VillageGlbPath);
            bool hasLegacyAssets = System.IO.File.Exists(VillageObjPath) && (System.IO.File.Exists(NerfPlyPath) || System.IO.File.Exists(TexturedGlbPath));
            if (hasSplatMode)
            {
                DestroyIfFound("AsrahaWorldStage");
                DestroyIfFound("AsrahaVillageScan");
                DestroyIfFound("AsrahaNerfCapture");
                DestroyIfFound("AsrahaTexturedGlbCapture");
                villageFit = SetupGaussianSplatWorld();
            }
            else if (hasGlbVillage)
            {
                DestroyIfFound("AsrahaWorldStage");
                DestroyIfFound("AsrahaTourSplat");
                DestroyIfFound("SplatCollisionProxy");
                DestroyIfFound("AsrahaNerfCapture");
                DestroyIfFound("AsrahaTexturedGlbCapture");
                villageFit = SetupGlbVillageWorld();
            }
            else if (hasLegacyAssets)
            {
                DestroyIfFound("AsrahaWorldStage");
                villageFit = SetupVillageScan();
                GameObject nerfCapture = SetupNerfCapture(villageFit);
                BuildWalkableFloorMap(villageFit != null ? villageFit.gameObject : null, nerfCapture, villageFit);
                SetupTexturedGlbCapture(villageFit, nerfCapture);
            }
            else
            {
                villageFit = SetupEmptyStage();
            }
            ArrangeWorldEnvironment(scene, villageFit);
            ApplyVrSkyAndCameraToActiveScene();
            ArrangePlayerOrigin(villageFit);
            TourJetFlightController jet = SetupJetFlyer(interactableLayer, villageFit);
            CreateVillageWaypoints(villageFit);
            AsrahaTourManager manager = SetupTourManagerAndHud(
                jet,
                villageFit,
                interactableLayer,
                interactableMask,
                interactionManager);

            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, TargetScenePath);
            RegisterSceneInBuildSettings(TargetScenePath);
            AssetDatabase.SaveAssets();

            Vector2 area = villageFit != null ? villageFit.AreaSizeXZ : Vector2.zero;
            Debug.Log($"[AsrahaTourSceneSetup] AsrahaTour scene ready! Village Area: {area.x:0.#}m x {area.y:0.#}m.");
        }

        private static void ConfigureVillageModelImport()
        {
            ModelImporter importer = AssetImporter.GetAtPath(VillageObjPath) as ModelImporter;
            if (importer == null) return;

            bool changed = false;
            if (!importer.addCollider)
            {
                importer.addCollider = true;
                changed = true;
            }
            if (!importer.isReadable)
            {
                importer.isReadable = true;
                changed = true;
            }
            if (importer.importNormals != ModelImporterNormals.Calculate)
            {
                importer.importNormals = ModelImporterNormals.Calculate;
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }
        }

        private static void DestroyIfFound(string objName)
        {
            GameObject go = GameObject.Find(objName);
            if (go != null) Object.DestroyImmediate(go);
        }

        private static TourVillageFit SetupEmptyStage()
        {
            DestroyIfFound("AsrahaTourSplat");
            DestroyIfFound("SplatCollisionProxy");
            DestroyIfFound("WalkableFloorMap");
            DestroyIfFound("VillagePerimeterBounds");
            DestroyIfFound("AsrahaVillageScan");
            DestroyIfFound("AsrahaNerfCapture");
            DestroyIfFound("AsrahaTexturedGlbCapture");
            DestroyIfFound("AsrahaWorldStage");

            GameObject stage = new GameObject("AsrahaWorldStage");
            TourVillageFit fit = stage.AddComponent<TourVillageFit>();

            GameObject floorGo = new GameObject("WalkableFloorMap");
            floorGo.isStatic = true;
            floorGo.transform.position = new Vector3(0f, -0.1f, 0f);
            BoxCollider floorCollider = floorGo.AddComponent<BoxCollider>();
            floorCollider.size = new Vector3(40f, 0.2f, 40f);
            floorGo.AddComponent<TeleportationArea>();

            Physics.SyncTransforms();
            fit.SetCapturesAndFloor(null, floorCollider);
            fit.SetPlayableBounds(new Vector3(-18f, -0.5f, -18f), new Vector3(18f, 14f, 18f));
            Debug.Log("[AsrahaTourSceneSetup] Cleared village model and prepared clean empty VR stage.");
            return fit;
        }

        private static TourVillageFit SetupGlbVillageWorld()
        {
            DestroyIfFound("AsrahaVillageScan");
            DestroyIfFound("WalkableFloorMap");
            DestroyIfFound("VillagePerimeterBounds");

            AssetDatabase.ImportAsset(VillageGlbPath, ImportAssetOptions.ForceUpdate);
            GameObject villageAsset = AssetDatabase.LoadAssetAtPath<GameObject>(VillageGlbPath);
            if (villageAsset == null)
            {
                Debug.LogWarning($"[AsrahaTourSceneSetup] GLB village asset not found at {VillageGlbPath}.");
                return SetupEmptyStage();
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(villageAsset);
            if (instance == null) instance = Object.Instantiate(villageAsset);
            if (PrefabUtility.IsPartOfPrefabInstance(instance))
            {
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }
            instance.name = "AsrahaVillageScan";
            GameObjectUtility.SetStaticEditorFlags(instance, 0);
            instance.isStatic = false;
            instance.transform.position = new Vector3(0f, GlbVillageGroundLiftY, 0f);
            instance.transform.rotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            BakeNativeGlbTexturesAndMaterials(instance);

            string meshDir = $"{VillageScanFolder}/Meshes";
            EnsureDirectory(meshDir);
            MeshFilter[] meshFilters = instance.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < meshFilters.Length; i++)
            {
                MeshFilter mf = meshFilters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                GameObjectUtility.SetStaticEditorFlags(mf.gameObject, 0);
                mf.gameObject.isStatic = false;

                string meshAssetPath = $"{meshDir}/glb_mesh_{i}.asset";
                Mesh meshCopy = Object.Instantiate(mf.sharedMesh);
                meshCopy.name = $"glb_mesh_{i}";
                meshCopy.RecalculateBounds();
                Mesh existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath);
                if (existingMesh != null)
                {
                    EditorUtility.CopySerialized(meshCopy, existingMesh);
                    Object.DestroyImmediate(meshCopy);
                    meshCopy = existingMesh;
                    EditorUtility.SetDirty(meshCopy);
                }
                else
                {
                    AssetDatabase.CreateAsset(meshCopy, meshAssetPath);
                }
                mf.sharedMesh = meshCopy;

                MeshCollider mc = mf.gameObject.GetComponent<MeshCollider>();
                if (mc == null) mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = meshCopy;
            }

            Physics.SyncTransforms();
            TourVillageFit fit = instance.AddComponent<TourVillageFit>();
            Collider smoothFloorCollider = BuildSmoothWalkableFloorForSplat(instance, null);

            Physics.SyncTransforms();
            fit.SetCapturesAndFloor(null, smoothFloorCollider);
            fit.SetPlayableBounds(PlayableVillageMin, PlayableVillageMax);
            CreateVillagePerimeterBounds(
                PlayableVillageMin + new Vector3(0.35f, 0f, 0.35f),
                PlayableVillageMax - new Vector3(0.35f, 0.1f, 0.35f));
            CreateHorizonBackdropSkirt();

            Debug.Log($"[AsrahaTourSceneSetup] Placed real-scale GLB village '{VillageGlbPath}' ({meshFilters.Length} parts, floorY lift {GlbVillageGroundLiftY}m) + smooth WalkableFloorMap + silhouette boundaries.");
            return fit;
        }

        private static void BakeNativeGlbTexturesAndMaterials(GameObject root)
        {
            if (root == null) return;

            string texDir = $"{VillageScanFolder}/Textures";
            string matDir = $"{VillageScanFolder}/Materials";
            EnsureDirectory(texDir);
            EnsureDirectory(matDir);

            Shader shader = Shader.Find("AsrahaTour/UnlitTexturedVR");
            if (shader == null) shader = Shader.Find("Unlit/Texture");
            if (shader == null) return;

            MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                if (mr == null) continue;

                Texture srcTex = mr.sharedMaterial != null ? mr.sharedMaterial.mainTexture : null;
                Texture2D nativeTex = null;
                if (srcTex != null)
                {
                    int w = Mathf.Min(srcTex.width, 2048);
                    int h = Mathf.Min(srcTex.height, 2048);
                    // Preserve aspect ratio if width/height clamped asymmetrically.
                    if (srcTex.width > 2048 || srcTex.height > 2048)
                    {
                        float scale = Mathf.Min(2048f / srcTex.width, 2048f / srcTex.height);
                        w = Mathf.Max(4, Mathf.RoundToInt(srcTex.width * scale));
                        h = Mathf.Max(4, Mathf.RoundToInt(srcTex.height * scale));
                    }

                    RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    Graphics.Blit(srcTex, rt);
                    RenderTexture prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    Texture2D copy = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
                    copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    copy.Apply();
                    RenderTexture.active = prev;
                    RenderTexture.ReleaseTemporary(rt);

                    string jpgPath = $"{texDir}/glb_tex_{i}.jpg";
                    System.IO.File.WriteAllBytes(jpgPath, ImageConversion.EncodeToJPG(copy, 92));
                    Object.DestroyImmediate(copy);
                    AssetDatabase.ImportAsset(jpgPath, ImportAssetOptions.ForceSynchronousImport);

                    TextureImporter ti = AssetImporter.GetAtPath(jpgPath) as TextureImporter;
                    if (ti != null)
                    {
                        ti.textureType = TextureImporterType.Default;
                        ti.sRGBTexture = true;
                        ti.mipmapEnabled = true;
                        ti.filterMode = FilterMode.Bilinear;
                        ti.wrapMode = TextureWrapMode.Clamp;
                        ti.anisoLevel = 1;
                        ti.maxTextureSize = 2048;
                        ti.textureCompression = TextureImporterCompression.Compressed;
                        TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
                        android.overridden = true;
                        android.maxTextureSize = 2048;
                        android.format = TextureImporterFormat.ASTC_6x6;
                        ti.SetPlatformTextureSettings(android);
                        ti.SaveAndReimport();
                    }

                    nativeTex = AssetDatabase.LoadAssetAtPath<Texture2D>(jpgPath);
                }

                string matPath = $"{matDir}/glb_mat_{i}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(shader) { name = $"glb_mat_{i}" };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else if (mat.shader != shader)
                {
                    mat.shader = shader;
                }

                if (nativeTex != null) mat.mainTexture = nativeTex;
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                EditorUtility.SetDirty(mat);
                mr.sharedMaterial = mat;
            }
        }

        private static TourVillageFit SetupGaussianSplatWorld()
        {
            DestroyIfFound("AsrahaTourSplat");
            DestroyIfFound("SplatCollisionProxy");
            DestroyIfFound("WalkableFloorMap");
            DestroyIfFound("VillagePerimeterBounds");

            bool useOptimizedSpz = System.IO.File.Exists(SplatSpzStreamingFile);
            string activeSourcePath = useOptimizedSpz ? SplatSpzRelativePath : SplatRelativePath;

            GameObject splatGo = new GameObject("AsrahaTourSplat");
            if (useOptimizedSpz)
            {
                // Pre-baked upright in splat-transform (-r -90,0,0); flip Y to align PLY (-X,-Y,+Z) with GLB (-X,+Y,+Z).
                splatGo.transform.position = Vector3.zero;
                splatGo.transform.rotation = Quaternion.identity;
                splatGo.transform.localScale = new Vector3(1f, -1f, 1f);
            }
            else
            {
                splatGo.transform.position = new Vector3(-0.5f, 0.05f, 1.8f);
                splatGo.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                splatGo.transform.localScale = new Vector3(1f, -1f, 1f);
            }

            var splatRenderer = splatGo.AddComponent<GaussianSplatting.Runtime.GaussianSplatRenderer>();
            splatRenderer.m_SourcePath = activeSourcePath;
            splatRenderer.m_SplatScale = 1f;
            splatRenderer.m_OpacityScale = 1f;
            splatRenderer.m_SHOrder = useOptimizedSpz ? 1 : 3;
            splatRenderer.Reload();

            TourVillageFit fit = splatGo.AddComponent<TourVillageFit>();

            GameObject colProxy = null;
            Collider proxyCollider = null;
            GameObject collisionAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SplatCollisionGlbPath);
            if (useOptimizedSpz && collisionAsset != null)
            {
                colProxy = (GameObject)PrefabUtility.InstantiatePrefab(collisionAsset);
                if (colProxy == null) colProxy = Object.Instantiate(collisionAsset);
                colProxy.name = "SplatCollisionProxy";
                colProxy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                colProxy.transform.localScale = Vector3.one;

                MeshRenderer[] colRenderers = colProxy.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < colRenderers.Length; i++)
                {
                    if (colRenderers[i] != null) colRenderers[i].enabled = false;
                }

                MeshFilter[] colFilters = colProxy.GetComponentsInChildren<MeshFilter>(true);
                for (int i = 0; i < colFilters.Length; i++)
                {
                    MeshFilter mf = colFilters[i];
                    if (mf == null || mf.sharedMesh == null) continue;
                    mf.gameObject.isStatic = true;
                    MeshCollider mc = mf.gameObject.GetComponent<MeshCollider>();
                    if (mc == null) mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    if (proxyCollider == null) proxyCollider = mc;
                }
            }

            Physics.SyncTransforms();
            Collider smoothFloorCollider = BuildSmoothWalkableFloorForSplat(colProxy, proxyCollider);

            Physics.SyncTransforms();
            Transform[] extraRoots = colProxy != null ? new[] { colProxy.transform } : null;
            fit.SetCapturesAndFloor(extraRoots, smoothFloorCollider != null ? smoothFloorCollider : proxyCollider);
            fit.SetPlayableBounds(PlayableVillageMin, PlayableVillageMax);
            CreateVillagePerimeterBounds(
                PlayableVillageMin + new Vector3(0.35f, 0f, 0.35f),
                PlayableVillageMax - new Vector3(0.35f, 0.3f, 0.35f));
            Debug.Log($"[AsrahaTourSceneSetup] Replaced scene with '{activeSourcePath}' + collision proxy ({(collisionAsset != null ? "splat_collision.glb + smooth WalkableFloorMap" : "flat fallback")}).");
            return fit;
        }

        private static Collider BuildSmoothWalkableFloorForSplat(GameObject colProxy, Collider proxyCollider)
        {
            const float cellSize = 0.6f;
            float minX = PlayableVillageMin.x - 2f;
            float maxX = PlayableVillageMax.x + 2f;
            float minZ = PlayableVillageMin.z - 2f;
            float maxZ = PlayableVillageMax.z + 2f;

            int nx = Mathf.Clamp(Mathf.CeilToInt((maxX - minX) / cellSize) + 1, 4, 220);
            int nz = Mathf.Clamp(Mathf.CeilToInt((maxZ - minZ) / cellSize) + 1, 4, 220);

            float[,] heights = new float[nx, nz];
            bool[,] valid = new bool[nx, nz];
            bool[,] scanCoverage = new bool[nx, nz];

            if (colProxy != null)
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    float wx = minX + ix * cellSize;
                    for (int iz = 0; iz < nz; iz++)
                    {
                        float wz = minZ + iz * cellSize;
                        // Check if any real scan geometry (floor, wall, or roof) exists at (wx, wz).
                        Ray coverRay = new Ray(new Vector3(wx, 9.0f, wz), Vector3.down);
                        if (proxyCollider != null)
                        {
                            if (proxyCollider.Raycast(coverRay, out _, 12.0f)) scanCoverage[ix, iz] = true;
                        }
                        else
                        {
                            RaycastHit[] coverHits = Physics.RaycastAll(coverRay, 12.0f, ~0, QueryTriggerInteraction.Ignore);
                            for (int h = 0; h < coverHits.Length; h++)
                            {
                                Transform t = coverHits[h].transform;
                                if (t == colProxy.transform || t.IsChildOf(colProxy.transform))
                                {
                                    scanCoverage[ix, iz] = true;
                                    break;
                                }
                            }
                        }

                        // Cast downward from chest height (1.20m) so roofs above are ignored.
                        Ray chestRay = new Ray(new Vector3(wx, 1.20f, wz), Vector3.down);
                        if (proxyCollider != null)
                        {
                            if (proxyCollider.Raycast(chestRay, out RaycastHit hit, 2.4f) && hit.normal.y >= 0.45f)
                            {
                                heights[ix, iz] = hit.point.y;
                                valid[ix, iz] = true;
                            }
                        }
                        else
                        {
                            RaycastHit[] hits = Physics.RaycastAll(chestRay, 2.4f, ~0, QueryTriggerInteraction.Ignore);
                            float bestY = float.MinValue;
                            for (int h = 0; h < hits.Length; h++)
                            {
                                Transform t = hits[h].transform;
                                if (t != colProxy.transform && !t.IsChildOf(colProxy.transform)) continue;
                                if (hits[h].normal.y < 0.45f) continue;
                                float y = hits[h].point.y;
                                if (y < -0.95f || y > 0.75f) continue;
                                if (y > bestY) bestY = y;
                            }
                            if (bestY > float.MinValue)
                            {
                                heights[ix, iz] = bestY;
                                valid[ix, iz] = true;
                            }
                        }
                    }
                }
            }

            // Fill small 1-cell scan shadows so valid walkable courtyard stays contiguous without leaking into void.
            bool[,] insideVillage = CloseGridMask(scanCoverage, nx, nz);

            float[,] nextH = new float[nx, nz];
            bool[,] nextV = new bool[nx, nz];
            for (int pass = 0; pass < 24; pass++)
            {
                bool anyMissing = false;
                for (int ix = 0; ix < nx; ix++)
                {
                    for (int iz = 0; iz < nz; iz++)
                    {
                        nextH[ix, iz] = heights[ix, iz];
                        nextV[ix, iz] = valid[ix, iz];
                        if (valid[ix, iz]) continue;

                        float sum = 0f;
                        int count = 0;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                int jx = ix + dx;
                                int jz = iz + dz;
                                if (jx >= 0 && jx < nx && jz >= 0 && jz < nz && valid[jx, jz])
                                {
                                    sum += heights[jx, jz];
                                    count++;
                                }
                            }
                        }

                        if (count > 0)
                        {
                            nextH[ix, iz] = sum / count;
                            nextV[ix, iz] = true;
                        }
                        else
                        {
                            anyMissing = true;
                        }
                    }
                }
                System.Array.Copy(nextH, heights, heights.Length);
                System.Array.Copy(nextV, valid, valid.Length);
                if (!anyMissing) break;
            }

            for (int ix = 0; ix < nx; ix++)
            {
                for (int iz = 0; iz < nz; iz++)
                {
                    if (!valid[ix, iz]) heights[ix, iz] = 0f;
                }
            }

            for (int s = 0; s < 4; s++)
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    for (int iz = 0; iz < nz; iz++)
                    {
                        float sum = heights[ix, iz] * 2f;
                        float weight = 2f;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                if (dx == 0 && dz == 0) continue;
                                int jx = ix + dx;
                                int jz = iz + dz;
                                if (jx >= 0 && jx < nx && jz >= 0 && jz < nz)
                                {
                                    sum += heights[jx, jz];
                                    weight += 1f;
                                }
                            }
                        }
                        nextH[ix, iz] = sum / weight;
                    }
                }
                System.Array.Copy(nextH, heights, heights.Length);
            }

            // Lift the smooth floor slightly above minor ground micro-bumps so CharacterController glides naturally.
            for (int ix = 0; ix < nx; ix++)
            {
                for (int iz = 0; iz < nz; iz++)
                {
                    heights[ix, iz] += 0.025f;
                }
            }

            Mesh floorMesh = BuildMaskedFloorGridMesh(nx, nz, minX, minZ, cellSize, heights, insideVillage);
            if (System.IO.File.Exists(FloorMapMeshPath)) AssetDatabase.DeleteAsset(FloorMapMeshPath);
            AssetDatabase.CreateAsset(floorMesh, FloorMapMeshPath);

            GameObject floorGo = new GameObject("WalkableFloorMap");
            floorGo.isStatic = true;
            MeshCollider floorCollider = floorGo.AddComponent<MeshCollider>();
            floorCollider.sharedMesh = floorMesh;
            floorGo.AddComponent<TeleportationArea>();

            CreateSilhouettePerimeterColliders(nx, nz, minX, minZ, cellSize, insideVillage);
            return floorCollider;
        }

        private static bool[,] CloseGridMask(bool[,] mask, int nx, int nz)
        {
            bool[,] dilated = new bool[nx, nz];
            for (int ix = 0; ix < nx; ix++)
            {
                for (int iz = 0; iz < nz; iz++)
                {
                    bool any = mask[ix, iz];
                    if (!any)
                    {
                        for (int dx = -1; dx <= 1 && !any; dx++)
                        {
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                int jx = ix + dx, jz = iz + dz;
                                if (jx >= 0 && jx < nx && jz >= 0 && jz < nz && mask[jx, jz])
                                {
                                    any = true;
                                    break;
                                }
                            }
                        }
                    }
                    dilated[ix, iz] = any;
                }
            }

            // Keep outer PlayableVillage bounds tight, erode 1 outer fringe back so edge walls stand inside the scan.
            bool[,] closed = new bool[nx, nz];
            for (int ix = 0; ix < nx; ix++)
            {
                for (int iz = 0; iz < nz; iz++)
                {
                    if (!dilated[ix, iz]) continue;
                    if (mask[ix, iz]) { closed[ix, iz] = true; continue; }
                    int solidNeighbors = 0;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            int jx = ix + dx, jz = iz + dz;
                            if (jx >= 0 && jx < nx && jz >= 0 && jz < nz && dilated[jx, jz]) solidNeighbors++;
                        }
                    }
                    closed[ix, iz] = solidNeighbors >= 6;
                }
            }
            return closed;
        }

        private static Mesh BuildMaskedFloorGridMesh(int nx, int nz, float minX, float minZ, float cellSize, float[,] heights, bool[,] mask)
        {
            Vector3[] verts = new Vector3[nx * nz];
            for (int ix = 0; ix < nx; ix++)
            {
                float wx = minX + ix * cellSize;
                for (int iz = 0; iz < nz; iz++)
                {
                    float wz = minZ + iz * cellSize;
                    verts[ix * nz + iz] = new Vector3(wx, heights[ix, iz], wz);
                }
            }

            List<int> tris = new List<int>((nx - 1) * (nz - 1) * 6);
            for (int ix = 0; ix < nx - 1; ix++)
            {
                for (int iz = 0; iz < nz - 1; iz++)
                {
                    if (!mask[ix, iz] && !mask[ix + 1, iz] && !mask[ix, iz + 1] && !mask[ix + 1, iz + 1]) continue;
                    int v00 = ix * nz + iz;
                    int v10 = (ix + 1) * nz + iz;
                    int v01 = ix * nz + (iz + 1);
                    int v11 = (ix + 1) * nz + (iz + 1);
                    tris.Add(v00); tris.Add(v01); tris.Add(v11);
                    tris.Add(v00); tris.Add(v11); tris.Add(v10);
                }
            }

            Mesh mesh = new Mesh
            {
                name = "WalkableFloorMap",
                indexFormat = verts.Length > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void CreateSilhouettePerimeterColliders(int nx, int nz, float minX, float minZ, float cellSize, bool[,] inside)
        {
            DestroyIfFound("VillageSilhouetteBounds");
            GameObject holder = new GameObject("VillageSilhouetteBounds");
            holder.isStatic = true;

            // Mark empty cells adjacent to valid scanned village cells, then merge along Z into slim wall segments.
            bool[,] isEdgeBlocker = new bool[nx, nz];
            for (int ix = 0; ix < nx; ix++)
            {
                for (int iz = 0; iz < nz; iz++)
                {
                    if (inside[ix, iz]) continue;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            int jx = ix + dx, jz = iz + dz;
                            if (jx >= 0 && jx < nx && jz >= 0 && jz < nz && inside[jx, jz])
                            {
                                isEdgeBlocker[ix, iz] = true;
                                break;
                            }
                        }
                        if (isEdgeBlocker[ix, iz]) break;
                    }
                }
            }

            int colliderCount = 0;
            float wallHeight = (PlayableVillageMax.y - PlayableVillageMin.y) + 4f;
            float wallCenterY = (PlayableVillageMin.y + PlayableVillageMax.y) * 0.5f;

            for (int ix = 0; ix < nx; ix++)
            {
                float wx = minX + ix * cellSize;
                int iz = 0;
                while (iz < nz)
                {
                    if (!isEdgeBlocker[ix, iz]) { iz++; continue; }
                    int startZ = iz;
                    while (iz < nz && isEdgeBlocker[ix, iz]) iz++;
                    int runLen = iz - startZ;
                    float zCenter = minZ + (startZ + (runLen - 1) * 0.5f) * cellSize;
                    float zSize = runLen * cellSize;
                    AddPerimeterCollider(holder.transform, $"EdgeWall_{colliderCount++}",
                        new Vector3(wx, wallCenterY, zCenter),
                        new Vector3(cellSize, wallHeight, zSize));
                }
            }

            Debug.Log($"[AsrahaTourSceneSetup] Built {colliderCount} silhouette perimeter colliders sealing scan edges.");
        }

        private static void CreateHorizonBackdropSkirt()
        {
            DestroyIfFound("HorizonBackdropSkirt");
            EnsureDirectory("Assets/AsrahaTour/Models");
            EnsureDirectory("Assets/AsrahaTour/Materials");

            const int segs = 72;
            const float centerX = 0.5f;
            const float centerZ = 1.0f;
            const float halfX = 14.8f;
            const float halfZ = 22.2f;
            const float outerRadius = 145f;
            const float innerY = -0.35f;
            const float outerY = -1.25f;

            Vector3[] verts = new Vector3[segs * 2];
            Vector2[] uvs = new Vector2[segs * 2];
            int[] tris = new int[segs * 6];

            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float dx = Mathf.Cos(a);
                float dz = Mathf.Sin(a);
                float rectScale = 1f / Mathf.Max(Mathf.Abs(dx) / halfX, Mathf.Abs(dz) / halfZ);

                verts[i * 2] = new Vector3(centerX + dx * rectScale, innerY, centerZ + dz * rectScale);
                verts[i * 2 + 1] = new Vector3(centerX + dx * outerRadius, outerY, centerZ + dz * outerRadius);
                uvs[i * 2] = new Vector2(i / (float)segs, 0f);
                uvs[i * 2 + 1] = new Vector2(i / (float)segs, 1f);
            }

            for (int i = 0; i < segs; i++)
            {
                int next = (i + 1) % segs;
                int i0 = i * 2;
                int o0 = i * 2 + 1;
                int i1 = next * 2;
                int o1 = next * 2 + 1;

                int t = i * 6;
                tris[t] = i0;
                tris[t + 1] = i1;
                tris[t + 2] = o0;
                tris[t + 3] = i1;
                tris[t + 4] = o1;
                tris[t + 5] = o0;
            }

            Mesh skirtMesh = AssetDatabase.LoadAssetAtPath<Mesh>(HorizonSkirtMeshPath);
            if (skirtMesh == null)
            {
                skirtMesh = new Mesh { name = "HorizonSkirtMesh" };
                AssetDatabase.CreateAsset(skirtMesh, HorizonSkirtMeshPath);
            }
            skirtMesh.Clear();
            skirtMesh.vertices = verts;
            skirtMesh.uv = uvs;
            skirtMesh.triangles = tris;
            skirtMesh.RecalculateNormals();
            skirtMesh.RecalculateBounds();
            EditorUtility.SetDirty(skirtMesh);

            Shader unlitVr = Shader.Find("AsrahaTour/UnlitTexturedVR");
            if (unlitVr == null) unlitVr = Shader.Find("Unlit/Color");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(HorizonSkirtMaterialPath);
            if (mat == null)
            {
                mat = new Material(unlitVr) { name = "HorizonSkirtMat" };
                AssetDatabase.CreateAsset(mat, HorizonSkirtMaterialPath);
            }
            if (unlitVr != null && mat.shader != unlitVr) mat.shader = unlitVr;
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", Texture2D.whiteTexture);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(0.55f, 0.50f, 0.43f, 1f));
            EditorUtility.SetDirty(mat);

            GameObject skirtObj = new GameObject("HorizonBackdropSkirt");
            skirtObj.isStatic = true;
            MeshFilter mf = skirtObj.AddComponent<MeshFilter>();
            mf.sharedMesh = skirtMesh;
            MeshRenderer mr = skirtObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static Material GetOrCreateWaypointBeaconMaterial()
        {
            EnsureDirectory("Assets/AsrahaTour/Materials");
            Shader shader = Shader.Find("AsrahaTour/UnlitTexturedVR");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(WaypointBeaconMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "WaypointBeaconMat" };
                AssetDatabase.CreateAsset(mat, WaypointBeaconMaterialPath);
            }
            if (shader != null && mat.shader != shader) mat.shader = shader;
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", Texture2D.whiteTexture);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(0.98f, 0.78f, 0.24f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void CreateVillageWaypoints(TourVillageFit villageFit)
        {
            DestroyIfFound("VillageWaypoints");
            GameObject holder = new GameObject("VillageWaypoints");

            Material beaconMat = GetOrCreateWaypointBeaconMaterial();
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);

            var spots = new (string title, Vector3 xzOrPos, bool startVisited, bool useExactY)[]
            {
                ("Entrance Lane", new Vector3(-0.5f, 0f, -10.5f), true, false),
                ("Central Courtyard", new Vector3(1.0f, 0f, 4.0f), false, false),
                ("North Street", new Vector3(8.0f, 0f, 15.0f), false, false),
                ("Rooftop Overlook", new Vector3(2.0f, 5.4f, 3.0f), false, true)
            };

            for (int i = 0; i < spots.Length; i++)
            {
                var spot = spots[i];
                float y = spot.useExactY
                    ? spot.xzOrPos.y
                    : (villageFit != null ? villageFit.SampleGroundY(spot.xzOrPos, 0f) + 1.55f : 1.55f);

                GameObject wpObj = new GameObject($"Waypoint_{i + 1}_{spot.title.Replace(" ", "")}");
                wpObj.transform.SetParent(holder.transform, false);
                wpObj.transform.position = new Vector3(spot.xzOrPos.x, y, spot.xzOrPos.z);

                GameObject visualRoot = new GameObject("Visual");
                visualRoot.transform.SetParent(wpObj.transform, false);

                GameObject ringObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ringObj.name = "HaloRing";
                ringObj.transform.SetParent(visualRoot.transform, false);
                ringObj.transform.localPosition = new Vector3(0f, -0.28f, 0f);
                ringObj.transform.localScale = new Vector3(0.52f, 0.02f, 0.52f);
                Collider ringCol = ringObj.GetComponent<Collider>();
                if (ringCol != null) Object.DestroyImmediate(ringCol);
                MeshRenderer ringRenderer = ringObj.GetComponent<MeshRenderer>();
                ringRenderer.sharedMaterial = beaconMat;
                ringRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ringRenderer.receiveShadows = false;

                GameObject crystalObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                crystalObj.name = "BeaconCrystal";
                crystalObj.transform.SetParent(visualRoot.transform, false);
                crystalObj.transform.localPosition = Vector3.zero;
                crystalObj.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
                crystalObj.transform.localScale = new Vector3(0.18f, 0.18f, 0.18f);
                Collider crystalCol = crystalObj.GetComponent<Collider>();
                if (crystalCol != null) Object.DestroyImmediate(crystalCol);
                MeshRenderer crystalRenderer = crystalObj.GetComponent<MeshRenderer>();
                crystalRenderer.sharedMaterial = beaconMat;
                crystalRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                crystalRenderer.receiveShadows = false;

                GameObject labelObj = new GameObject("BeaconLabel");
                labelObj.transform.SetParent(visualRoot.transform, false);
                labelObj.transform.localPosition = new Vector3(0f, 0.34f, 0f);
                TextMeshPro tmp = labelObj.AddComponent<TextMeshPro>();
                if (font != null) tmp.font = font;
                tmp.fontSize = 1.6f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.text = spot.title;
                RectTransform rt = labelObj.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(3.6f, 1.1f);

                TourWaypointBeacon beacon = wpObj.AddComponent<TourWaypointBeacon>();
                beacon.Configure(spot.title, ringRenderer, crystalRenderer, tmp, visualRoot.transform, spot.startVisited);
            }
        }

        [MenuItem("AsrahaTour/Verify Real-World Scene & Render Preview")]
        public static void VerifyRealWorldSceneAndRenderPreview()
        {
            Scene scene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
            XROrigin origin = Object.FindAnyObjectByType<XROrigin>();
            GameObject village = GameObject.Find("AsrahaVillageScan");
            if (origin == null || village == null)
            {
                Debug.LogError("[Verify] Missing XR Origin or AsrahaVillageScan.");
                return;
            }

            MeshRenderer[] renderers = village.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material m = renderers[i].sharedMaterial;
                Texture t = m != null ? m.mainTexture : null;
                Debug.Log($"[VerifyPart {i}] {renderers[i].name}: mat={(m != null ? m.name : "NULL")}, shader={(m != null && m.shader != null ? m.shader.name : "NULL")}, tex={(t != null ? $"{t.name} {t.width}x{t.height}" : "NULL")}");
            }

            TourVillageFit fit = village.GetComponent<TourVillageFit>();
            Vector3[] walkProbes = { new Vector3(-0.5f, 0f, -8f), new Vector3(0f, 0f, -2f), new Vector3(0f, 0f, 4f), new Vector3(4f, 0f, 8f), new Vector3(8f, 0f, 15f) };
            foreach (Vector3 p in walkProbes)
            {
                float gy = fit != null ? fit.SampleGroundY(p, -99f) : -99f;
                Debug.Log($"[VerifyGround] ({p.x:0.#}, {p.z:0.#}) -> floorY={gy:0.000}m");
            }

            // Capsule collision sanity check: walking forward vs walking into walls vs flying through ceiling.
            Vector3 startFeet = origin.transform.position;
            Vector3 p1 = startFeet + Vector3.up * 0.35f;
            Vector3 p2 = startFeet + Vector3.up * 1.45f;
            bool clearForward = !Physics.CapsuleCast(p1, p2, 0.24f, Vector3.forward, out RaycastHit fwdHit, 4.0f, ~0, QueryTriggerInteraction.Ignore);
            bool blockedLeftWall = Physics.CapsuleCast(p1, p2, 0.24f, Vector3.left, out RaycastHit leftHit, 6.0f, ~0, QueryTriggerInteraction.Ignore);
            bool blockedRightWall = Physics.CapsuleCast(p1, p2, 0.24f, Vector3.right, out RaycastHit rightHit, 6.0f, ~0, QueryTriggerInteraction.Ignore);
            bool blockedCeiling = Physics.CapsuleCast(p1, p2, 0.24f, Vector3.up, out RaycastHit ceilHit, 10.0f, ~0, QueryTriggerInteraction.Ignore);
            Debug.Log($"[VerifyPhysics] clearForward4m={clearForward} (hit={(clearForward ? "none" : fwdHit.collider.name)}), blockedLeft={blockedLeftWall} ({(blockedLeftWall ? $"{leftHit.collider.name}@{leftHit.distance:0.2f}m" : "none")}), blockedRight={blockedRightWall} ({(blockedRightWall ? $"{rightHit.collider.name}@{rightHit.distance:0.2f}m" : "none")}), blockedCeiling={blockedCeiling} ({(blockedCeiling ? $"{ceilHit.collider.name}@{ceilHit.distance:0.2f}m" : "none")})");

            // Render eye-level preview PNG from player start facing down the lane (+Z).
            GameObject camGo = new GameObject("VerifyPreviewCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 72f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 500f;
            camGo.transform.position = new Vector3(VillageStartXZ.x, 1.60f, VillageStartXZ.z);
            camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0.05f, -0.05f, 1f), Vector3.up);

            RenderTexture rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            Texture2D snap = new Texture2D(960, 540, TextureFormat.RGBA32, false);
            snap.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            snap.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            string previewDir = "/Users/mdaqil/.gemini/antigravity/brain/0f44d2ed-d264-4fb8-bba4-6ff2c6cf62c7/scratch";
            System.IO.Directory.CreateDirectory(previewDir);
            string outPng = System.IO.Path.Combine(previewDir, "village_eye_preview.png");
            System.IO.File.WriteAllBytes(outPng, ImageConversion.EncodeToPNG(snap));
            Object.DestroyImmediate(snap);
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo);
            Debug.Log($"[VerifyPreview] Saved eye-level render to '{outPng}'.");
        }

        private static void CreateVillagePerimeterBounds(Vector3 min, Vector3 max)
        {
            GameObject perimeter = new GameObject("VillagePerimeterBounds");
            perimeter.isStatic = true;

            const float wallThickness = 2.0f;
            float width = (max.x - min.x) + wallThickness * 2f;
            float depth = (max.z - min.z) + wallThickness * 2f;
            float height = (max.y - min.y) + 8f;
            float midX = (min.x + max.x) * 0.5f;
            float midY = (min.y + max.y) * 0.5f;
            float midZ = (min.z + max.z) * 0.5f;

            AddPerimeterCollider(perimeter.transform, "BackWall", new Vector3(midX, midY, min.z - wallThickness * 0.5f), new Vector3(width, height, wallThickness));
            AddPerimeterCollider(perimeter.transform, "EndWall", new Vector3(midX, midY, max.z + wallThickness * 0.5f), new Vector3(width, height, wallThickness));
            AddPerimeterCollider(perimeter.transform, "LeftWall", new Vector3(min.x - wallThickness * 0.5f, midY, midZ), new Vector3(wallThickness, height, depth));
            AddPerimeterCollider(perimeter.transform, "RightWall", new Vector3(max.x + wallThickness * 0.5f, midY, midZ), new Vector3(wallThickness, height, depth));
            AddPerimeterCollider(perimeter.transform, "SkyCeiling", new Vector3(midX, max.y + wallThickness * 0.5f, midZ), new Vector3(width, wallThickness, depth));
        }

        private static void AddPerimeterCollider(Transform parent, string name, Vector3 center, Vector3 size)
        {
            GameObject wall = new GameObject(name);
            wall.isStatic = true;
            wall.transform.SetParent(parent, false);
            wall.transform.position = center;
            BoxCollider box = wall.AddComponent<BoxCollider>();
            box.size = size;
        }

        private static TourVillageFit SetupVillageScan()
        {
            GameObject existing = GameObject.Find("AsrahaVillageScan");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject villageAsset = AssetDatabase.LoadAssetAtPath<GameObject>(VillageObjPath);
            if (villageAsset == null)
            {
                Debug.LogWarning($"[AsrahaTourSceneSetup] Village scan model not found at {VillageObjPath}.");
                return null;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(villageAsset);
            instance.name = "AsrahaVillageScan";
            instance.transform.position = Vector3.zero;
            instance.transform.rotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            // Make photogrammetry scan materials crisp & natural (matte, no plastic glare) + add TeleportationArea.
            EnsureDirectory(VillageScanFolder + "/Materials");
            MeshRenderer[] renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
            {
                MeshRenderer mr = renderers[rIdx];
                if (mr == null) continue;
                GameObject childGo = mr.gameObject;
                childGo.isStatic = true;

                if (childGo.GetComponent<MeshCollider>() == null)
                {
                    childGo.AddComponent<MeshCollider>();
                }
                if (childGo.GetComponent<TeleportationArea>() == null)
                {
                    childGo.AddComponent<TeleportationArea>();
                }

                Material[] mats = mr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material mat = mats[i];
                    if (mat == null || AssetDatabase.IsSubAsset(mat) || mat.mainTexture == null)
                    {
                        mat = GetOrCreateVillageMaterial(rIdx, mats[i]);
                        mats[i] = mat;
                    }
                    if (mat != null)
                    {
                        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.05f);
                        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
                        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
                        EditorUtility.SetDirty(mat);
                    }
                }
                mr.sharedMaterials = mats;
            }

            TourVillageFit fit = instance.AddComponent<TourVillageFit>();
            fit.RecalculateBounds();

            // Shift the village vertically so its inner walkable ground rests right at Y = 0.
            float centerGroundY = SampleClusterMedianGroundY(instance.transform, fit.WorldBounds, 3.0f, fit.WorldBounds.center.y);
            instance.transform.position = new Vector3(0f, -centerGroundY, 0f);
            Physics.SyncTransforms();
            fit.RecalculateBounds();

            return fit;
        }

        private static GameObject SetupNerfCapture(TourVillageFit villageFit)
        {
            GameObject existing = GameObject.Find("AsrahaNerfCapture");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject nerfAsset = AssetDatabase.LoadAssetAtPath<GameObject>(NerfPlyPath);
            if (nerfAsset == null)
            {
                Debug.LogWarning($"[AsrahaTourSceneSetup] NeRF capture not found at {NerfPlyPath}.");
                return null;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(nerfAsset);
            if (instance == null) instance = Object.Instantiate(nerfAsset);
            instance.name = "AsrahaNerfCapture";
            instance.transform.position = Vector3.zero;
            instance.transform.rotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            Shader nerfShader = Shader.Find("AsrahaTour/VertexColorNeRF");
            Material nerfMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/AsrahaTour/Models/NerfCapture/NerfVertexColor.mat");
            if (nerfMat == null && nerfShader != null)
            {
                nerfMat = new Material(nerfShader) { name = "NerfVertexColor" };
                AssetDatabase.CreateAsset(nerfMat, "Assets/AsrahaTour/Models/NerfCapture/NerfVertexColor.mat");
            }
            else if (nerfMat != null && nerfShader != null && nerfMat.shader != nerfShader)
            {
                nerfMat.shader = nerfShader;
                EditorUtility.SetDirty(nerfMat);
            }

            int chunkCount = 0;
            int totalVerts = 0;
            int totalTris = 0;
            int coloredVerts = 0;
            MeshRenderer[] renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                if (mr == null) continue;
                GameObjectUtility.SetStaticEditorFlags(mr.gameObject, 0);
                if (nerfMat != null) mr.sharedMaterial = nerfMat;
                if (mr.gameObject.GetComponent<MeshCollider>() == null)
                {
                    mr.gameObject.AddComponent<MeshCollider>();
                }
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    chunkCount++;
                    totalVerts += mf.sharedMesh.vertexCount;
                    totalTris += mf.sharedMesh.triangles.Length / 3;
                    coloredVerts += mf.sharedMesh.colors32.Length;
                }
            }
            Debug.Log($"[AsrahaTourSceneSetup] NeRF loaded: chunks={chunkCount}, verts={totalVerts}, tris={totalTris}, colored={coloredVerts}, shader={(nerfMat != null && nerfMat.shader != null ? nerfMat.shader.name : "null")}");

            Physics.SyncTransforms();
            Bounds rawBounds = ComputeCombinedRendererBounds(instance.transform);
            if (rawBounds.size.x > 32f || rawBounds.size.z > 32f)
            {
                float targetScale = 22f / Mathf.Max(rawBounds.size.x, rawBounds.size.z);
                instance.transform.localScale = Vector3.one * targetScale;
                Physics.SyncTransforms();
                rawBounds = ComputeCombinedRendererBounds(instance.transform);
            }
            float nerfGroundY = SampleClusterMedianGroundY(instance.transform, rawBounds, Mathf.Min(12f, rawBounds.extents.x * 0.65f), rawBounds.center.y);

            float targetCenterX = 36f;
            if (villageFit != null)
            {
                Bounds vBounds = villageFit.WorldBounds;
                targetCenterX = vBounds.max.x + (rawBounds.size.x * 0.5f) + 2.5f - rawBounds.center.x;
            }

            instance.transform.position = new Vector3(targetCenterX, -nerfGroundY, -rawBounds.center.z);
            Physics.SyncTransforms();

            if (villageFit != null)
            {
                villageFit.SetCapturesAndFloor(new[] { instance.transform }, null);
            }

            return instance;
        }

        private static GameObject SetupTexturedGlbCapture(TourVillageFit villageFit, GameObject nerfCapture)
        {
            GameObject existing = GameObject.Find("AsrahaTexturedGlbCapture");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject glbAsset = AssetDatabase.LoadAssetAtPath<GameObject>(TexturedGlbPath);
            if (glbAsset == null)
            {
                Debug.LogWarning($"[AsrahaTourSceneSetup] Textured GLB not found at {TexturedGlbPath}.");
                return null;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(glbAsset);
            if (instance == null) instance = Object.Instantiate(glbAsset);
            instance.name = "AsrahaTexturedGlbCapture";
            instance.transform.position = Vector3.zero;
            instance.transform.rotation = Quaternion.Euler(0f, 155f, 0f);
            instance.transform.localScale = Vector3.one;

            MeshRenderer[] renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].gameObject.isStatic = true;
                }
            }

            Physics.SyncTransforms();
            Bounds rawBounds = ComputeCombinedRendererBounds(instance.transform);
            Vector3 placementXZ = new Vector3(-4.2f, 0f, 4.5f);
            float groundY = villageFit != null ? villageFit.SampleGroundY(placementXZ, 0f) : 0f;
            instance.transform.position = new Vector3(
                placementXZ.x - rawBounds.center.x,
                groundY - rawBounds.min.y,
                placementXZ.z - rawBounds.center.z);
            Physics.SyncTransforms();

            if (villageFit != null)
            {
                GameObject floorGo = GameObject.Find("WalkableFloorMap");
                MeshCollider floorCol = floorGo != null ? floorGo.GetComponent<MeshCollider>() : null;
                var extras = new List<Transform>();
                if (nerfCapture != null) extras.Add(nerfCapture.transform);
                extras.Add(instance.transform);
                villageFit.SetCapturesAndFloor(extras.ToArray(), floorCol);
            }

            Debug.Log($"[AsrahaTourSceneSetup] Textured GLB placed at {instance.transform.position}, bounds={rawBounds.size}");
            return instance;
        }

        private static void BuildWalkableFloorMap(GameObject villageObj, GameObject nerfObj, TourVillageFit villageFit)
        {
            GameObject oldFloorMap = GameObject.Find("WalkableFloorMap");
            if (oldFloorMap != null) Object.DestroyImmediate(oldFloorMap);

            Bounds combined = new Bounds(Vector3.zero, new Vector3(30f, 10f, 30f));
            bool hasBounds = false;
            if (villageObj != null)
            {
                combined = ComputeCombinedRendererBounds(villageObj.transform);
                hasBounds = true;
            }
            if (nerfObj != null)
            {
                Bounds nb = ComputeCombinedRendererBounds(nerfObj.transform);
                if (hasBounds) combined.Encapsulate(nb);
                else { combined = nb; hasBounds = true; }
            }

            const float cellSize = 0.5f;
            const float margin = 2.0f;
            float minX = combined.min.x - margin;
            float maxX = combined.max.x + margin;
            float minZ = combined.min.z - margin;
            float maxZ = combined.max.z + margin;

            int nx = Mathf.Clamp(Mathf.CeilToInt((maxX - minX) / cellSize) + 1, 4, 240);
            int nz = Mathf.Clamp(Mathf.CeilToInt((maxZ - minZ) / cellSize) + 1, 4, 240);

            float[,] heights = new float[nx, nz];
            bool[,] valid = new bool[nx, nz];

            // Sample walkable floor band around Y=0 (ignoring roofs/tree overhangs above +2.6m and noise below -3.5m).
            for (int ix = 0; ix < nx; ix++)
            {
                float wx = minX + ix * cellSize;
                for (int iz = 0; iz < nz; iz++)
                {
                    float wz = minZ + iz * cellSize;
                    Ray ray = new Ray(new Vector3(wx, 2.8f, wz), Vector3.down);
                    RaycastHit[] hits = Physics.RaycastAll(ray, 6.5f, ~0, QueryTriggerInteraction.Ignore);

                    float bestY = float.MinValue;
                    for (int h = 0; h < hits.Length; h++)
                    {
                        Transform t = hits[h].transform;
                        bool isCapture = (villageObj != null && (t == villageObj.transform || t.IsChildOf(villageObj.transform)))
                            || (nerfObj != null && (t == nerfObj.transform || t.IsChildOf(nerfObj.transform)));
                        if (!isCapture) continue;
                        if (hits[h].normal.y < 0.35f) continue;

                        float y = hits[h].point.y;
                        if (y < -3.2f || y > 2.4f) continue;
                        if (y > bestY) bestY = y;
                    }

                    if (bestY > float.MinValue)
                    {
                        heights[ix, iz] = bestY;
                        valid[ix, iz] = true;
                    }
                }
            }

            // Fill holes and the bridge between the two captures from nearest valid neighbors.
            float[,] nextH = new float[nx, nz];
            bool[,] nextV = new bool[nx, nz];
            for (int pass = 0; pass < 24; pass++)
            {
                bool anyMissing = false;
                for (int ix = 0; ix < nx; ix++)
                {
                    for (int iz = 0; iz < nz; iz++)
                    {
                        nextH[ix, iz] = heights[ix, iz];
                        nextV[ix, iz] = valid[ix, iz];
                        if (valid[ix, iz]) continue;

                        float sum = 0f;
                        int count = 0;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                int jx = ix + dx;
                                int jz = iz + dz;
                                if (jx >= 0 && jx < nx && jz >= 0 && jz < nz && valid[jx, jz])
                                {
                                    sum += heights[jx, jz];
                                    count++;
                                }
                            }
                        }

                        if (count > 0)
                        {
                            nextH[ix, iz] = sum / count;
                            nextV[ix, iz] = true;
                        }
                        else
                        {
                            anyMissing = true;
                        }
                    }
                }
                System.Array.Copy(nextH, heights, heights.Length);
                System.Array.Copy(nextV, valid, valid.Length);
                if (!anyMissing) break;
            }

            for (int ix = 0; ix < nx; ix++)
            {
                for (int iz = 0; iz < nz; iz++)
                {
                    if (!valid[ix, iz]) heights[ix, iz] = 0f;
                }
            }

            // Smooth micro photogrammetry/NeRF bumps so CharacterController never snags on >45° spikes.
            for (int s = 0; s < 3; s++)
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    for (int iz = 0; iz < nz; iz++)
                    {
                        float sum = heights[ix, iz] * 2f;
                        float weight = 2f;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                if (dx == 0 && dz == 0) continue;
                                int jx = ix + dx;
                                int jz = iz + dz;
                                if (jx >= 0 && jx < nx && jz >= 0 && jz < nz)
                                {
                                    sum += heights[jx, jz];
                                    weight += 1f;
                                }
                            }
                        }
                        nextH[ix, iz] = sum / weight;
                    }
                }
                System.Array.Copy(nextH, heights, heights.Length);
            }

            // Remove raw noisy colliders from visual scan meshes so walking uses ONLY the smooth mapped floor.
            StripRawScanColliders(villageObj);
            StripRawScanColliders(nerfObj);

            Mesh floorMesh = BuildFloorGridMesh(nx, nz, minX, minZ, cellSize, heights);
            if (System.IO.File.Exists(FloorMapMeshPath)) AssetDatabase.DeleteAsset(FloorMapMeshPath);
            AssetDatabase.CreateAsset(floorMesh, FloorMapMeshPath);

            GameObject floorGo = new GameObject("WalkableFloorMap");
            floorGo.isStatic = true;
            MeshCollider floorCollider = floorGo.AddComponent<MeshCollider>();
            floorCollider.sharedMesh = floorMesh;
            floorGo.AddComponent<TeleportationArea>();

            Physics.SyncTransforms();
            if (villageFit != null)
            {
                Transform[] extras = nerfObj != null ? new[] { nerfObj.transform } : null;
                villageFit.SetCapturesAndFloor(extras, floorCollider);
            }
        }

        private static void StripRawScanColliders(GameObject root)
        {
            if (root == null) return;
            MeshCollider[] colliders = root.GetComponentsInChildren<MeshCollider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null) Object.DestroyImmediate(colliders[i]);
            }
            TeleportationArea[] teleports = root.GetComponentsInChildren<TeleportationArea>(true);
            for (int i = 0; i < teleports.Length; i++)
            {
                if (teleports[i] != null) Object.DestroyImmediate(teleports[i]);
            }
        }

        private static Mesh BuildFloorGridMesh(int nx, int nz, float minX, float minZ, float cellSize, float[,] heights)
        {
            Vector3[] verts = new Vector3[nx * nz];
            for (int ix = 0; ix < nx; ix++)
            {
                float wx = minX + ix * cellSize;
                for (int iz = 0; iz < nz; iz++)
                {
                    float wz = minZ + iz * cellSize;
                    verts[ix * nz + iz] = new Vector3(wx, heights[ix, iz], wz);
                }
            }

            int quadCount = (nx - 1) * (nz - 1);
            int[] tris = new int[quadCount * 6];
            int t = 0;
            for (int ix = 0; ix < nx - 1; ix++)
            {
                for (int iz = 0; iz < nz - 1; iz++)
                {
                    int v00 = ix * nz + iz;
                    int v10 = (ix + 1) * nz + iz;
                    int v01 = ix * nz + (iz + 1);
                    int v11 = (ix + 1) * nz + (iz + 1);

                    // Winding oriented so +Y faces upward in Unity left-handed coordinates.
                    tris[t++] = v00;
                    tris[t++] = v01;
                    tris[t++] = v11;
                    tris[t++] = v00;
                    tris[t++] = v11;
                    tris[t++] = v10;
                }
            }

            Mesh mesh = new Mesh
            {
                name = "WalkableFloorMapMesh",
                indexFormat = verts.Length > 65535
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Bounds ComputeCombinedRendererBounds(Transform root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(root.position, new Vector3(30f, 10f, 30f));

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                if (renderers[i] != null) b.Encapsulate(renderers[i].bounds);
            }
            return b;
        }

        private static float SampleClusterMedianGroundY(Transform root, Bounds bounds, float radius, float fallbackY)
        {
            List<float> samples = new List<float>();
            float step = Mathf.Max(0.8f, radius * 0.35f);
            float rayTop = bounds.max.y + 4f;
            float rayDist = bounds.size.y + 12f;

            for (float dx = -radius; dx <= radius; dx += step)
            {
                for (float dz = -radius; dz <= radius; dz += step)
                {
                    Vector3 origin = new Vector3(bounds.center.x + dx, rayTop, bounds.center.z + dz);
                    RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, rayDist, ~0, QueryTriggerInteraction.Ignore);
                    float bestGroundHit = float.MinValue;
                    float floorCeiling = bounds.min.y + bounds.size.y * 0.35f;
                    for (int i = 0; i < hits.Length; i++)
                    {
                        Transform t = hits[i].transform;
                        if (t != root && !t.IsChildOf(root)) continue;
                        if (hits[i].normal.y < 0.55f) continue;
                        if (hits[i].point.y > floorCeiling) continue;
                        if (hits[i].point.y > bestGroundHit) bestGroundHit = hits[i].point.y;
                    }
                    if (bestGroundHit > float.MinValue)
                    {
                        samples.Add(bestGroundHit);
                    }
                }
            }

            if (samples.Count == 0) return fallbackY;
            samples.Sort();
            return samples[samples.Count / 2];
        }

        private static Material GetOrCreateVillageMaterial(int partIndex, Material sourceMat)
        {
            string matName = sourceMat != null && !string.IsNullOrEmpty(sourceMat.name)
                ? sourceMat.name
                : $"mat_{partIndex}";
            string matPath = $"{VillageScanFolder}/Materials/{matName}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Standard");
            Material mat = new Material(shader) { color = Color.white };
            Texture tex = sourceMat != null ? sourceMat.mainTexture : null;
            if (tex == null)
            {
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{VillageScanFolder}/tex_{partIndex}.jpg");
            }
            if (tex != null) mat.mainTexture = tex;
            mat.SetFloat("_Glossiness", 0.05f);
            mat.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(mat, matPath);
            return mat;
        }

        private static void ArrangeWorldEnvironment(Scene scene, TourVillageFit villageFit)
        {
            if (scene.IsValid())
            {
                GameObject[] roots = scene.GetRootGameObjects();
                for (int r = 0; r < roots.Length; r++)
                {
                    GameObject root = roots[r];
                    if (root == null) continue;
                    if (PrefabUtility.IsPrefabAssetMissing(root))
                    {
                        Object.DestroyImmediate(root);
                        continue;
                    }
                    for (int i = 0; i < ExtraSceneObjectsToRemove.Length; i++)
                    {
                        if (root.name == ExtraSceneObjectsToRemove[i])
                        {
                            Object.DestroyImmediate(root);
                            break;
                        }
                    }
                }
            }

            // Invisible safety floor below the village scan so walking past the scan edge cannot fall forever.
            GameObject oldFloor = GameObject.Find("VillageSafetyFloor");
            if (oldFloor != null) Object.DestroyImmediate(oldFloor);

            GameObject safetyFloor = new GameObject("VillageSafetyFloor");
            float floorY = villageFit != null ? (villageFit.WorldBounds.min.y - 0.85f) : -1.5f;
            Vector3 center = villageFit != null ? villageFit.WorldBounds.center : Vector3.zero;
            safetyFloor.transform.position = new Vector3(center.x, floorY, center.z);
            BoxCollider collider = safetyFloor.AddComponent<BoxCollider>();
            collider.size = new Vector3(240f, 1f, 240f);
        }

        /// <summary>
        /// Applies the Android player/graphics settings this VR build needs. Lives beside the
        /// build entry point rather than in scene setup: a project-wide settings change belongs
        /// with the build that requires it, and a mistake here must not break the editor assembly.
        /// </summary>
        public static void ConfigureAndroidPlayerSettings()
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[]
            {
                UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3
            });
            PlayerSettings.stripUnusedMeshComponents = false;
            Object[] psAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (psAssets != null && psAssets.Length > 0 && psAssets[0] != null)
            {
                SerializedObject psSo = new SerializedObject(psAssets[0]);
                SerializedProperty vmask = psSo.FindProperty("VertexChannelCompressionMask");
                if (vmask != null)
                {
                    vmask.intValue = 0;
                    psSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        private static void ConfigureSkyboxAndShadersForVR()
        {
            EnsureAlwaysIncludedShader("AsrahaTour/DaylightSkyboxVR");
            EnsureAlwaysIncludedShader("AsrahaTour/CubemapSkyboxVR");
            EnsureAlwaysIncludedShader("AsrahaTour/UnlitTexturedVR");
            EnsureAlwaysIncludedShader("AsrahaTour/VertexColorNeRF");
            EnsureAlwaysIncludedShader("Unlit/Texture");

            TextureImporter importer = AssetImporter.GetAtPath(SkyboxTexturePath) as TextureImporter;
            if (importer != null)
            {
                TextureImporterSettings settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                bool changed = false;

                if (importer.textureType != TextureImporterType.Default)
                {
                    importer.textureType = TextureImporterType.Default;
                    settings.textureType = TextureImporterType.Default;
                    changed = true;
                }
                if (importer.textureShape != TextureImporterShape.TextureCube)
                {
                    importer.textureShape = TextureImporterShape.TextureCube;
                    settings.textureShape = TextureImporterShape.TextureCube;
                    changed = true;
                }
                if (importer.generateCubemap != TextureImporterGenerateCubemap.Cylindrical)
                {
                    importer.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
                    settings.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
                    changed = true;
                }
                if (settings.cubemapConvolution != TextureImporterCubemapConvolution.None)
                {
                    settings.cubemapConvolution = TextureImporterCubemapConvolution.None;
                    changed = true;
                }
                if (!importer.mipmapEnabled)
                {
                    importer.mipmapEnabled = true;
                    settings.mipmapEnabled = true;
                    changed = true;
                }
                if (importer.filterMode != FilterMode.Trilinear)
                {
                    importer.filterMode = FilterMode.Trilinear;
                    settings.filterMode = FilterMode.Trilinear;
                    changed = true;
                }
                if (importer.maxTextureSize < 2048)
                {
                    importer.maxTextureSize = 2048;
                    changed = true;
                }
                if (!importer.sRGBTexture)
                {
                    importer.sRGBTexture = true;
                    settings.sRGBTexture = true;
                    changed = true;
                }
                if (importer.alphaIsTransparency)
                {
                    importer.alphaIsTransparency = false;
                    settings.alphaIsTransparency = false;
                    changed = true;
                }

                if (changed)
                {
                    importer.SetTextureSettings(settings);
                    importer.SaveAndReimport();
                }
            }

            EnsureDirectory("Assets/AsrahaTour/Materials");
            Shader skyShader = Shader.Find("AsrahaTour/DaylightSkyboxVR");
            if (skyShader == null) skyShader = Shader.Find("AsrahaTour/CubemapSkyboxVR");

            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(VrSkyboxMaterialPath);
            if (skyMat == null && skyShader != null)
            {
                skyMat = new Material(skyShader) { name = "AsrahaSkyboxVR" };
                AssetDatabase.CreateAsset(skyMat, VrSkyboxMaterialPath);
            }
            if (skyMat != null)
            {
                if (skyShader != null && skyMat.shader != skyShader) skyMat.shader = skyShader;
                if (skyMat.HasProperty("_SkyTopColor")) skyMat.SetColor("_SkyTopColor", new Color(0.42f, 0.66f, 0.90f, 1f));
                if (skyMat.HasProperty("_SkyMidColor")) skyMat.SetColor("_SkyMidColor", new Color(0.67f, 0.82f, 0.95f, 1f));
                if (skyMat.HasProperty("_HorizonColor")) skyMat.SetColor("_HorizonColor", new Color(0.88f, 0.85f, 0.78f, 1f));
                if (skyMat.HasProperty("_GroundColor")) skyMat.SetColor("_GroundColor", new Color(0.55f, 0.50f, 0.43f, 1f));
                if (skyMat.HasProperty("_SunDir")) skyMat.SetVector("_SunDir", new Vector4(0.32f, 0.58f, 0.75f, 0f));
                if (skyMat.HasProperty("_SunColor")) skyMat.SetColor("_SunColor", new Color(1.0f, 0.96f, 0.86f, 1f));
                if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", 1.0f);
                EditorUtility.SetDirty(skyMat);
            }
        }

        private static void ApplyVrSkyAndCameraToActiveScene()
        {
            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(VrSkyboxMaterialPath);
            if (skyMat != null)
            {
                RenderSettings.skybox = skyMat;
            }
            RenderSettings.fog = false;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.68f, 0.78f, 0.90f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.84f, 0.80f, 0.72f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.48f, 0.43f, 0.36f, 1f);
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1.0f;

            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                {
                    lights[i].color = new Color(1.0f, 0.96f, 0.88f, 1f);
                    lights[i].intensity = 1.15f;
                    EditorUtility.SetDirty(lights[i]);
                }
            }

            // Remove stale lightmap/ambient data baked for the legacy stadium scene.
            Lightmapping.lightingDataAsset = null;

            ReflectionProbe[] probes = Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None);
            for (int i = 0; i < probes.Length; i++)
            {
                ReflectionProbe p = probes[i];
                if (p == null) continue;
                p.clearFlags = UnityEngine.Rendering.ReflectionProbeClearFlags.Skybox;
                p.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
                p.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.OnAwake;
                EditorUtility.SetDirty(p);
            }

            Camera[] cams = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
            for (int i = 0; i < cams.Length; i++)
            {
                Camera cam = cams[i];
                if (cam == null) continue;
                cam.clearFlags = CameraClearFlags.Skybox;
                if (cam.nearClipPlane < 0.05f) cam.nearClipPlane = 0.05f;
                if (cam.farClipPlane < 1500f) cam.farClipPlane = 1500f;
                cam.allowHDR = false;
                cam.allowMSAA = true;
                EditorUtility.SetDirty(cam);
            }
        }

        private static void EnsureAlwaysIncludedShader(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) return;

            Object graphicsSettings = UnityEngine.Rendering.GraphicsSettings.GetGraphicsSettings();
            if (graphicsSettings == null) return;

            SerializedObject so = new SerializedObject(graphicsSettings);
            SerializedProperty list = so.FindProperty("m_AlwaysIncludedShaders");
            if (list == null || !list.isArray) return;

            for (int i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) return;
            }

            int idx = list.arraySize;
            list.InsertArrayElementAtIndex(idx);
            list.GetArrayElementAtIndex(idx).objectReferenceValue = shader;
            so.ApplyModifiedProperties();
        }

        private static void ArrangePlayerOrigin(TourVillageFit villageFit)
        {
            XROrigin origin = Object.FindAnyObjectByType<XROrigin>();
            if (origin == null) return;

            float groundY = villageFit != null ? villageFit.SampleGroundY(VillageStartXZ, 0f) : 0f;
            origin.transform.position = new Vector3(VillageStartXZ.x, groundY + 0.22f, VillageStartXZ.z);
            origin.transform.rotation = Quaternion.identity;

            CharacterController cc = origin.GetComponent<CharacterController>();
            if (cc == null) cc = origin.gameObject.AddComponent<CharacterController>();
            cc.height = 1.75f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.slopeLimit = 45f;
            cc.stepOffset = 0.25f;
            cc.skinWidth = 0.03f;
            cc.radius = 0.25f;

            // XRI 3.x: the LocomotionMediator owns provider wiring. Adding the legacy
            // LocomotionSystem alongside it makes the editor warn about mixed locomotion.
            XRBodyTransformer bodyTransformer = origin.GetComponent<XRBodyTransformer>();
            if (bodyTransformer == null) bodyTransformer = origin.gameObject.AddComponent<XRBodyTransformer>();
            bodyTransformer.xrOrigin = origin;
            bodyTransformer.useCharacterControllerIfExists = true;

            LocomotionMediator mediator = origin.GetComponent<LocomotionMediator>();
            if (mediator == null) mediator = origin.gameObject.AddComponent<LocomotionMediator>();

            LocomotionProvider[] providers = origin.GetComponentsInChildren<LocomotionProvider>(true);
            for (int i = 0; i < providers.Length; i++)
            {
                if (providers[i] == null) continue;
                providers[i].mediator = mediator;
            }

#pragma warning disable CS0618
            ContinuousMoveProviderBase moveProvider = origin.GetComponent<ContinuousMoveProviderBase>();
            if (moveProvider != null)
            {
                moveProvider.enabled = true;
                moveProvider.moveSpeed = 2.3f;
                moveProvider.enableStrafe = true;
                moveProvider.enableFly = false;
                moveProvider.useGravity = true;
                moveProvider.gravityApplicationMode = ContinuousMoveProviderBase.GravityApplicationMode.Immediately;
            }

            CharacterControllerDriver legacyDriver = origin.GetComponent<CharacterControllerDriver>();
            if (legacyDriver == null) legacyDriver = origin.gameObject.AddComponent<CharacterControllerDriver>();
            if (moveProvider != null) legacyDriver.locomotionProvider = moveProvider;
#pragma warning restore CS0618
        }

        private static TourJetFlightController SetupJetFlyer(int interactableLayer, TourVillageFit villageFit)
        {
            GameObject broomObj = GameObject.Find("Broomstick");
            if (broomObj == null)
            {
                Debug.LogWarning("[AsrahaTourSceneSetup] Broomstick (Jet Flyer) not found in base scene.");
                return null;
            }

            broomObj.layer = interactableLayer;
            // Directly in front of the spawn so the tour opens on the broom straight ahead;
            // the manager fine-tunes ground height and facing at runtime.
            Vector3 broomXZ = new Vector3(VillageStartXZ.x, 0f, VillageStartXZ.z + 1.15f);
            float groundY = villageFit != null ? villageFit.SampleGroundY(broomXZ, 0f) : 0f;
            broomObj.transform.position = new Vector3(broomXZ.x, groundY + 0.9f, broomXZ.z);
            broomObj.transform.rotation = Quaternion.Euler(-58f, 0f, 0f);

            TourJetFlightController controller = broomObj.GetComponent<TourJetFlightController>();
            if (controller == null) controller = broomObj.AddComponent<TourJetFlightController>();
            if (broomObj.GetComponent<ToggleGrabLatch>() == null) broomObj.AddComponent<ToggleGrabLatch>();
            if (broomObj.GetComponent<TourAnimeVfx>() == null) broomObj.AddComponent<TourAnimeVfx>();

            controller.ApplyVillageScaleAndBounds();
            return controller;
        }

        private static AsrahaTourManager SetupTourManagerAndHud(
            TourJetFlightController jet,
            TourVillageFit villageFit,
            int interactableLayer,
            InteractionLayerMask interactableMask,
            XRInteractionManager interactionManager)
        {
            GameObject oldManager = GameObject.Find("AsrahaTourManager");
            if (oldManager != null) Object.DestroyImmediate(oldManager);

            GameObject oldHud = GameObject.Find("AsrahaTourHUD");
            if (oldHud != null) Object.DestroyImmediate(oldHud);

            GameObject oldOrb = GameObject.Find("StartTourOrb");
            if (oldOrb != null) Object.DestroyImmediate(oldOrb);

            GameObject legacyCanvas = GameObject.Find("Canvas");
            if (legacyCanvas != null) legacyCanvas.SetActive(false);

            GameObject managerObj = new GameObject("AsrahaTourManager");
            AsrahaTourManager manager = managerObj.AddComponent<AsrahaTourManager>();
            managerObj.AddComponent<TourMenuRayController>();

            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);

            GameObject hudObj = new GameObject("AsrahaTourHUD");
            Canvas canvas = hudObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            hudObj.AddComponent<CanvasScaler>();
            hudObj.AddComponent<GraphicRaycaster>();
            hudObj.AddComponent<TrackedDeviceGraphicRaycaster>();

            float groundY = villageFit != null ? villageFit.SampleGroundY(VillageStartXZ, 0f) : 0f;
            RectTransform hudRect = hudObj.GetComponent<RectTransform>();
            hudRect.position = new Vector3(VillageStartXZ.x, groundY + 1.55f, VillageStartXZ.z + 2.65f);
            hudRect.sizeDelta = new Vector2(1160f, 540f);
            hudRect.localScale = Vector3.one * 0.0026f;

            GameObject bgObj = new GameObject("Background");
            bgObj.transform.SetParent(hudObj.transform, false);
            Image bgImg = bgObj.AddComponent<Image>();
            bgImg.color = new Color(0.05f, 0.08f, 0.14f, 0.92f);
            RectTransform bgRect = bgObj.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            GameObject topBar = new GameObject("AccentBar");
            topBar.transform.SetParent(hudObj.transform, false);
            Image barImg = topBar.AddComponent<Image>();
            barImg.color = new Color(0.95f, 0.74f, 0.2f, 0.95f);
            barImg.raycastTarget = false;
            RectTransform barRect = topBar.GetComponent<RectTransform>();
            barRect.anchoredPosition = new Vector2(0f, 262f);
            barRect.sizeDelta = new Vector2(1140f, 10f);

            TextMeshProUGUI titleTmp = CreateHudText(hudObj.transform, "TitleText", "ASRAHA VILLAGE TOUR", font, 46f, new Vector2(0f, 200f), new Vector2(1040f, 70f));
            titleTmp.color = new Color(1f, 0.86f, 0.34f, 1f);
            titleTmp.fontStyle = FontStyles.Bold;

            TextMeshProUGUI subTmp = CreateHudText(hudObj.transform, "SubtitleText", "EXPLORE ON FOOT, TELEPORT, OR FLY ABOVE THE VILLAGE", font, 26f, new Vector2(0f, 140f), new Vector2(1040f, 44f));
            subTmp.color = new Color(0.74f, 0.92f, 1f, 0.95f);

            Vector2 area = villageFit != null ? villageFit.AreaSizeXZ : new Vector2(28f, 32f);
            TextMeshProUGUI areaInfoText = CreateHudText(hudObj.transform, "AreaInfoText", $"VILLAGE AREA: {area.x:0.#}m × {area.y:0.#}m  •  1:1 REAL SCALE", font, 28f, new Vector2(0f, 76f), new Vector2(980f, 48f));
            areaInfoText.color = new Color(0.95f, 0.96f, 0.98f, 1f);

            TextMeshProUGUI statusText = CreateHudText(hudObj.transform, "StatusText", "POINT RAY & CLICK START  OR  GRAB GOLD ORB", font, 28f, new Vector2(0f, 10f), new Vector2(1020f, 60f));

            Button startBtn = CreateHudButton(hudObj.transform, "StartButton", "START TOUR", font, 34f, new Vector2(-240f, -95f), new Vector2(340f, 84f),
                new Color(0.76f, 0.54f, 0.14f, 1f), new Color(0.96f, 0.74f, 0.22f, 1f));
            UnityEventTools.AddPersistentListener(startBtn.onClick, manager.StartTour);

            Button resetBtn = CreateHudButton(hudObj.transform, "ResetButton", "RESET START", font, 26f, new Vector2(110f, -95f), new Vector2(270f, 80f),
                new Color(0.14f, 0.24f, 0.38f, 1f), new Color(0.24f, 0.42f, 0.65f, 1f));
            UnityEventTools.AddPersistentListener(resetBtn.onClick, manager.ResetToVillageCenter);

            Button vigBtn = CreateHudButton(hudObj.transform, "VignetteButton", "VIGNETTE: ON", font, 24f, new Vector2(400f, -95f), new Vector2(260f, 80f),
                new Color(0.12f, 0.22f, 0.3f, 1f), new Color(0.2f, 0.4f, 0.54f, 1f));
            UnityEventTools.AddPersistentListener(vigBtn.onClick, manager.ToggleComfortVignette);

            TextMeshProUGUI controlsTip = CreateHudText(hudObj.transform, "ControlsHint",
                "LEFT STICK = WALK  •  GRIP BROOM = FLY  •  DROP AT BACK/SIDE = ATTACH  •  B/Y = MENU",
                font, 20f, new Vector2(0f, -205f), new Vector2(1080f, 54f));
            controlsTip.color = new Color(0.72f, 0.86f, 1f, 0.92f);

            // Portable Wrist HUD attached to LeftHand Base Controller.
            TextMeshProUGUI wristTitle = null;
            TextMeshProUGUI wristJet = null;
            TextMeshProUGUI wristSpeed = null;
            TextMeshProUGUI wristAlt = null;
            GameObject leftHand = GameObject.Find("LeftHand Base Controller");
            if (leftHand != null)
            {
                Transform oldWrist = leftHand.transform.Find("PortableWristHUD");
                if (oldWrist != null) Object.DestroyImmediate(oldWrist.gameObject);

                GameObject wristObj = new GameObject("PortableWristHUD");
                wristObj.transform.SetParent(leftHand.transform, false);
                wristObj.transform.localPosition = new Vector3(0f, 0.085f, -0.02f);
                wristObj.transform.localRotation = Quaternion.Euler(55f, 0f, 0f);

                Canvas wristCanvas = wristObj.AddComponent<Canvas>();
                wristCanvas.renderMode = RenderMode.WorldSpace;
                wristObj.AddComponent<CanvasScaler>();

                RectTransform wristRect = wristObj.GetComponent<RectTransform>();
                wristRect.sizeDelta = new Vector2(270f, 120f);
                wristRect.localScale = Vector3.one * 0.0007f;

                GameObject wristBg = new GameObject("Background");
                wristBg.transform.SetParent(wristObj.transform, false);
                Image wristBgImg = wristBg.AddComponent<Image>();
                wristBgImg.color = new Color(0.05f, 0.07f, 0.12f, 0.88f);
                RectTransform wristBgRect = wristBg.GetComponent<RectTransform>();
                wristBgRect.anchorMin = Vector2.zero;
                wristBgRect.anchorMax = Vector2.one;
                wristBgRect.offsetMin = Vector2.zero;
                wristBgRect.offsetMax = Vector2.zero;

                wristTitle = CreateHudText(wristObj.transform, "WristTitle", "ASRAHA TOUR", font, 24f, new Vector2(-60f, 26f), new Vector2(135f, 45f));
                wristTitle.color = new Color(1f, 0.85f, 0.3f, 1f);
                wristJet = CreateHudText(wristObj.transform, "WristJet", "JET: FREE", font, 22f, new Vector2(68f, 26f), new Vector2(125f, 45f));
                wristSpeed = CreateHudText(wristObj.transform, "WristSpeed", "SPD 0.0 m/s", font, 22f, new Vector2(-60f, -26f), new Vector2(135f, 42f));
                wristAlt = CreateHudText(wristObj.transform, "WristAlt", "ALT 0.0m", font, 22f, new Vector2(68f, -26f), new Vector2(125f, 42f));
            }

            // Floating gold orb within arm's reach to start instantly.
            GameObject orbObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orbObj.name = "StartTourOrb";
            orbObj.layer = interactableLayer;
            orbObj.transform.position = new Vector3(VillageStartXZ.x + 0.55f, groundY + 1.05f, VillageStartXZ.z + 1.05f);
            orbObj.transform.localScale = Vector3.one * 0.18f;

            Renderer orbRenderer = orbObj.GetComponent<Renderer>();
            if (orbRenderer != null) orbRenderer.sharedMaterial = GetOrCreateStartOrbMaterial();

            XRSimpleInteractable orbInteractable = orbObj.AddComponent<XRSimpleInteractable>();
            orbInteractable.interactionLayers = interactableMask;
            if (interactionManager != null) orbInteractable.interactionManager = interactionManager;

            SerializedObject so = new SerializedObject(manager);
            so.FindProperty("jetController").objectReferenceValue = jet;
            so.FindProperty("villageFit").objectReferenceValue = villageFit;
            so.FindProperty("welcomeHudObject").objectReferenceValue = hudObj;
            so.FindProperty("startOrbInteractable").objectReferenceValue = orbInteractable;
            so.FindProperty("areaInfoText").objectReferenceValue = areaInfoText;
            so.FindProperty("statusText").objectReferenceValue = statusText;
            so.FindProperty("startButtonLabel").objectReferenceValue = startBtn.GetComponentInChildren<TextMeshProUGUI>();
            so.FindProperty("vignetteButtonLabel").objectReferenceValue = vigBtn.GetComponentInChildren<TextMeshProUGUI>();
            so.FindProperty("wristTitleText").objectReferenceValue = wristTitle;
            so.FindProperty("wristJetStateText").objectReferenceValue = wristJet;
            so.FindProperty("wristSpeedText").objectReferenceValue = wristSpeed;
            so.FindProperty("wristAltitudeText").objectReferenceValue = wristAlt;
            so.ApplyModifiedPropertiesWithoutUndo();

            return manager;
        }

        private static Button CreateHudButton(
            Transform parent,
            string name,
            string label,
            TMP_FontAsset font,
            float fontSize,
            Vector2 pos,
            Vector2 size,
            Color normalCol,
            Color highlightCol)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.color = normalCol;
            Button btn = go.AddComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.normalColor = normalCol;
            cb.highlightedColor = highlightCol;
            cb.pressedColor = highlightCol * 1.15f;
            cb.selectedColor = highlightCol;
            btn.colors = cb;

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;

            TextMeshProUGUI lbl = CreateHudText(go.transform, "Label", label, font, fontSize, Vector2.zero, size - new Vector2(16f, 10f));
            lbl.fontStyle = FontStyles.Bold;
            return btn;
        }

        private static Material GetOrCreateStartOrbMaterial()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(StartOrbMaterialPath);
            if (mat != null) return mat;

            Shader shader = Shader.Find("Standard");
            mat = new Material(shader) { color = new Color(0.95f, 0.75f, 0.15f, 1f) };
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(0.75f, 0.52f, 0.05f));
            AssetDatabase.CreateAsset(mat, StartOrbMaterialPath);
            return mat;
        }

        private static TextMeshProUGUI CreateHudText(
            Transform parent,
            string name,
            string text,
            TMP_FontAsset font,
            float fontSize,
            Vector2 anchoredPos,
            Vector2 sizeDelta)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            if (font != null) tmp.font = font;

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = sizeDelta;
            return tmp;
        }

        private static void RegisterSceneInBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(scenePath, true)
            };
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void EnsureDirectory(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
