using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Coordinates the standalone Asraha Village Free-Roam Tour:
    /// welcome board with raycast UI & movement lock, village-area telemetry,
    /// walking/teleporting + jet flying, comfort vignette toggle, and wrist HUD readout.
    /// </summary>
    public class AsrahaTourManager : MonoBehaviour
    {
        public static AsrahaTourManager Instance { get; private set; }

        [Header("Scene References")]
        [SerializeField] private TourJetFlightController jetController;
        [SerializeField] private TourVillageFit villageFit;
        [SerializeField] private GameObject welcomeHudObject;
        [SerializeField] private XRSimpleInteractable startOrbInteractable;

        [Header("Welcome HUD Texts")]
        [SerializeField] private TextMeshProUGUI areaInfoText;
        [SerializeField] private TextMeshProUGUI statusText;
        [SerializeField] private TextMeshProUGUI startButtonLabel;
        [SerializeField] private TextMeshProUGUI vignetteButtonLabel;

        [Header("Portable Wrist HUD UI")]
        [SerializeField] private TextMeshProUGUI wristTitleText;
        [SerializeField] private TextMeshProUGUI wristJetStateText;
        [SerializeField] private TextMeshProUGUI wristSpeedText;
        [SerializeField] private TextMeshProUGUI wristAltitudeText;

        [Header("Optional Quick-Start Input")]
        [SerializeField] private InputActionReference quickStartAction;

        private AudioSource uiAudioSource;
        private TourMenuRayController menuRayController;
        private VrComfortVignette comfortVignette;

        private bool isTourActive;
        private bool hasStartedOnce;
        private float groundReferenceY;
        private TourWaypointBeacon[] waypoints;
        private int visitedWaypoints;
        private int totalWaypoints;
        private bool syncedInitialWaypoints;

        public bool IsTourActive => isTourActive;
        public bool HasStartedOnce => hasStartedOnce;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (jetController == null) jetController = FindAnyObjectByType<TourJetFlightController>();
            if (villageFit == null) villageFit = FindAnyObjectByType<TourVillageFit>();

            uiAudioSource = GetComponent<AudioSource>();
            if (uiAudioSource == null) uiAudioSource = gameObject.AddComponent<AudioSource>();
            uiAudioSource.playOnAwake = false;
            uiAudioSource.spatialBlend = 0f;

            menuRayController = GetComponent<TourMenuRayController>();
            if (menuRayController == null) menuRayController = gameObject.AddComponent<TourMenuRayController>();

            comfortVignette = VrComfortVignette.EnsureInstance();

            Transform hudT = welcomeHudObject != null ? welcomeHudObject.transform : null;
            Transform orbT = startOrbInteractable != null ? startOrbInteractable.transform : null;
            menuRayController.BindSceneTargets(hudT, orbT);
        }

        private void OnEnable()
        {
            if (quickStartAction != null && quickStartAction.action != null)
            {
                quickStartAction.action.performed += OnQuickStartPerformed;
            }
            if (startOrbInteractable != null)
            {
                startOrbInteractable.selectEntered.AddListener(OnStartOrbSelected);
            }
        }

        private void OnDisable()
        {
            if (quickStartAction != null && quickStartAction.action != null)
            {
                quickStartAction.action.performed -= OnQuickStartPerformed;
            }
            if (startOrbInteractable != null)
            {
                startOrbInteractable.selectEntered.RemoveListener(OnStartOrbSelected);
            }
        }

        private void Start()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            Unity.XR.Oculus.Utils.foveatedRenderingLevel = 2;
            Unity.XR.Oculus.Utils.useDynamicFoveatedRendering = true;
#endif
            if (villageFit != null)
            {
                villageFit.RecalculateBounds();
                groundReferenceY = villageFit.SampleGroundY(Vector3.zero, villageFit.WorldBounds.min.y);
            }
            jetController?.ApplyVillageScaleAndBounds();
            LogQuestRenderDiagnostics();
            waypoints = FindObjectsByType<TourWaypointBeacon>(FindObjectsSortMode.None);
            RefreshWaypointCount();
            TourSfx.StartAmbientBreeze();
            TourAtmosphere.EnsureInstance();
            TourVillageLife.EnsureInstance();
            TourVillageLife.Instance?.AnnounceMorning();
            TourMemoryCards.EnsureInstance();
            TourEagleGuide.EnsureInstance();
            TourRingTrail.EnsureInstance();
            TourGlassPanel.EnsureInstance();
            TourDiagnostics.EnsureInstance();
            TourAvatar.EnsureInstance();
            PositionPlayerInFrontOfBroom();
            jetController?.AnchorResetPoint();
            EnterWelcomeState();
        }

        /// <summary>
        /// Places the player 1.15 m from the broom, facing it, with the broom seated on the
        /// mapped floor at grab height and turned to present itself — the tour opens on the
        /// glass panel marking the grab target straight ahead.
        /// </summary>
        private void PositionPlayerInFrontOfBroom()
        {
            if (jetController == null) return;
            Unity.XR.CoreUtils.XROrigin origin = FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
            if (origin == null) return;

            Transform broom = jetController.transform;
            Vector3 broomP = broom.position;

            if (villageFit != null)
            {
                float floorY = villageFit.SampleGroundY(broomP, villageFit.WorldBounds.min.y);
                broomP.y = floorY + 0.9f;
                broom.position = broomP;
            }

            Vector3 originP = origin.transform.position;
            Vector2 flat = new Vector2(originP.x - broomP.x, originP.z - broomP.z);
            float dist = flat.magnitude;
            if (dist < 0.85f || dist > 1.55f)
            {
                Vector2 dir = dist > 0.05f ? flat / dist : new Vector2(0f, -1f);
                Vector3 target = broomP + new Vector3(dir.x, 0f, dir.y) * 1.15f;
                origin.transform.position = new Vector3(target.x, originP.y, target.z);
            }

            Vector3 toBroom = broom.position - origin.transform.position;
            toBroom.y = 0f;
            if (toBroom.sqrMagnitude > 0.001f)
            {
                float targetYaw = Mathf.Atan2(toBroom.x, toBroom.z) * Mathf.Rad2Deg;
                float headYaw = Camera.main != null ? Camera.main.transform.eulerAngles.y : 0f;
                origin.transform.rotation = Quaternion.Euler(0f, targetYaw - headYaw, 0f) * origin.transform.rotation;

                // Present the broom's face to the player, keeping its original pitch/roll character.
                float yawToPlayer = Mathf.Atan2(-toBroom.x, -toBroom.z) * Mathf.Rad2Deg;
                Vector3 euler = broom.eulerAngles;
                broom.rotation = Quaternion.Euler(euler.x, yawToPlayer, euler.z);
            }
        }

        public void NotifyWaypointVisited()
        {
            RefreshWaypointCount();
            RefreshWristHud();
        }

        private void LogQuestRenderDiagnostics()
        {
#if !DEVELOPMENT_BUILD && !UNITY_EDITOR
            // Per-renderer string building on device startup is pure cost in a shipped APK.
            return;
#else
            GameObject village = GameObject.Find("AsrahaVillageScan");
            if (village == null)
            {
                Debug.LogWarning("[QuestDiag] AsrahaVillageScan not found.");
                return;
            }
            Debug.Log($"[QuestDiag] gfx={SystemInfo.graphicsDeviceType} ({SystemInfo.graphicsDeviceName})");
            MeshRenderer[] mrs = village.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < mrs.Length; i++)
            {
                MeshFilter mf = mrs[i].GetComponent<MeshFilter>();
                Mesh mesh = mf != null ? mf.sharedMesh : null;
                Material mat = mrs[i].sharedMaterial;
                Texture2D tex = mat != null ? mat.mainTexture as Texture2D : null;
                Debug.Log($"[QuestDiag] {mrs[i].name}: static={mrs[i].isPartOfStaticBatch} verts={(mesh != null ? mesh.vertexCount : -1)} mat={(mat != null ? mat.name : "NULL")} shader={(mat != null && mat.shader != null ? $"{mat.shader.name}(ok={mat.shader.isSupported})" : "NULL")} tex={(tex != null ? $"{tex.name} {tex.width}x{tex.height} {tex.format}" : "NULL")}");
            }
#endif
        }

        private void RefreshWaypointCount()
        {
            if (waypoints == null) waypoints = FindObjectsByType<TourWaypointBeacon>(FindObjectsSortMode.None);
            totalWaypoints = waypoints != null ? waypoints.Length : 0;
            visitedWaypoints = 0;
            if (waypoints == null) return;
            for (int i = 0; i < waypoints.Length; i++)
            {
                if (waypoints[i] != null && waypoints[i].IsVisited) visitedWaypoints++;
            }
        }

        private void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (!isTourActive && Input.GetKeyDown(KeyCode.Space))
            {
                StartTour();
            }
#endif
            RefreshWristHud();
        }

        public void StartTour()
        {
            isTourActive = true;
            hasStartedOnce = true;

            menuRayController?.SetMenuMode(false);
            if (welcomeHudObject != null) welcomeHudObject.SetActive(false);
            if (startOrbInteractable != null) startOrbInteractable.gameObject.SetActive(false);

            TourSfx.PlayTourStart(uiAudioSource);
            RefreshWristHud();
        }

        public void TogglePauseMenu()
        {
            if (isTourActive)
            {
                isTourActive = false;
                // The curved glass panel takes over pause presentation; the flat HUD stays retired.
                if (startButtonLabel != null) startButtonLabel.text = "RESUME TOUR";
                if (statusText != null) statusText.text = "TOUR PAUSED  •  GRAB BROOM TO RESUME";
                menuRayController?.SetMenuMode(true);
                TourSfx.PlayUiTick(uiAudioSource);
            }
            else
            {
                StartTour();
            }
        }

        public void ResetToVillageCenter()
        {
            TourSfx.PlayUiTick(uiAudioSource);
            jetController?.ResetToStart();
            PositionPlayerInFrontOfBroom();
            jetController?.AnchorResetPoint();
            if (statusText != null) statusText.text = "RETURNED TO ASRAHA CENTER";
        }

        public void ToggleComfortVignette()
        {
            if (comfortVignette == null) comfortVignette = VrComfortVignette.EnsureInstance();
            comfortVignette.IsEnabled = !comfortVignette.IsEnabled;
            TourSfx.PlayUiTick(uiAudioSource);
            RefreshVignetteLabel();
        }

        private void EnterWelcomeState()
        {
            isTourActive = false;
            hasStartedOnce = false;
            menuRayController?.SetMenuMode(true);

            // The glass panel above the broom is the welcome screen now; the old flat
            // HUD and the click-to-start orb stay retired so the only way in is the grab.
            if (welcomeHudObject != null) welcomeHudObject.SetActive(false);
            if (startOrbInteractable != null) startOrbInteractable.gameObject.SetActive(false);
            if (startButtonLabel != null) startButtonLabel.text = "START TOUR";

            if (areaInfoText != null && villageFit != null)
            {
                Vector2 size = villageFit.AreaSizeXZ;
                areaInfoText.text = $"VILLAGE AREA: {size.x:0.#}m × {size.y:0.#}m  •  1:1 REAL SCALE";
            }

            if (statusText != null)
            {
                statusText.text = "GRAB THE BROOM TO START";
            }

            RefreshVignetteLabel();
            RefreshWristHud();
        }

        private void RefreshVignetteLabel()
        {
            if (vignetteButtonLabel != null && comfortVignette != null)
            {
                vignetteButtonLabel.text = comfortVignette.IsEnabled ? "VIGNETTE: ON" : "VIGNETTE: OFF";
            }
        }

        private void RefreshWristHud()
        {
            if (!syncedInitialWaypoints)
            {
                syncedInitialWaypoints = true;
                RefreshWaypointCount();
            }

            if (wristTitleText != null)
            {
                if (isTourActive && totalWaypoints > 0)
                {
                    wristTitleText.text = $"SPOTS {visitedWaypoints}/{totalWaypoints}";
                }
                else
                {
                    wristTitleText.text = isTourActive ? "ASRAHA TOUR" : "READY TO ROAM";
                }
            }

            if (wristJetStateText != null)
            {
                if (jetController == null)
                {
                    wristJetStateText.text = "JET: FREE";
                }
                else if (jetController.IsHeld)
                {
                    wristJetStateText.text = jetController.IsBoosting ? "JET: BOOST" : "JET: FLYING";
                }
                else if (jetController.IsHolstered)
                {
                    wristJetStateText.text = jetController.ActiveHolsterSlot == TourJetFlightController.HolsterSlot.Back
                        ? "JET: BACK"
                        : "JET: SIDE";
                }
                else
                {
                    wristJetStateText.text = "JET: FREE";
                }
            }

            if (wristSpeedText != null)
            {
                if (jetController != null && !jetController.IsHeld)
                {
                    float gSpd = jetController.CurrentGroundSpeed;
                    wristSpeedText.text = $"{(jetController.IsBriskWalk ? "BRISK" : "WALK")} {gSpd:0.0}";
                }
                else
                {
                    float spd = jetController != null ? jetController.CurrentSpeed : 0f;
                    wristSpeedText.text = $"FLY {spd:0.0} m/s";
                }
            }

            if (wristAltitudeText != null && Camera.main != null)
            {
                float alt = Mathf.Max(0f, Camera.main.transform.position.y - groundReferenceY - 1.5f);
                wristAltitudeText.text = $"ALT {alt:0.0}m";
            }
        }

        private void OnQuickStartPerformed(InputAction.CallbackContext ctx)
        {
            if (!isTourActive) StartTour();
        }

        private void OnStartOrbSelected(SelectEnterEventArgs args)
        {
            if (!isTourActive) StartTour();
        }
    }
}
