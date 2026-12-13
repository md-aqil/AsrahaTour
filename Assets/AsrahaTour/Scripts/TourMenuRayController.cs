using System.Collections.Generic;
using PrimeTween;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Locks player translation/teleportation until Start Tour is pressed, enables dual-hand UI raycast
    /// pointing in the welcome menu, supports raycast-clicking StartTourOrb, and lets B/Y toggle the menu.
    /// </summary>
    public class TourMenuRayController : MonoBehaviour
    {
        [SerializeField] private float hudDistanceInFront = 2.6f;
        [SerializeField] private float hudHeightOffset = 0.25f;
        [SerializeField] private float hudScale = 0.0026f;

        private readonly List<XRRayInteractor> menuRays = new List<XRRayInteractor>();
        private readonly List<XRInteractorLineVisual> menuLineVisuals = new List<XRInteractorLineVisual>();
        private readonly Dictionary<XRRayInteractor, bool> prevTriggerDown = new Dictionary<XRRayInteractor, bool>();

        private XROrigin xrOrigin;
        private ContinuousMoveProvider moveProvider;
        private UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation.TeleportationProvider teleportProvider;
        private GameObject rightTeleportController;

        private Transform hudTransform;
        private Transform startOrbTransform;
        private Vector3 startOrbBasePos;
        private bool? lastMenuActiveState;
        private bool wasMenuTogglePressed;

        private void Awake()
        {
            xrOrigin = FindAnyObjectByType<XROrigin>();
            if (xrOrigin != null)
            {
                moveProvider = xrOrigin.GetComponent<ContinuousMoveProvider>();
                teleportProvider = xrOrigin.GetComponent<UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation.TeleportationProvider>();
            }

            rightTeleportController = GameObject.Find("RightHand Teleport Controller");
            DisableLegacyUiSwitcher();
            SetupMenuRays();
        }

        public void BindSceneTargets(Transform hud, Transform orb)
        {
            hudTransform = hud;
            startOrbTransform = orb;
            if (startOrbTransform != null) startOrbBasePos = startOrbTransform.position;
        }

        public void PlaceHudInFrontOfPlayer()
        {
            if (hudTransform == null || Camera.main == null) return;

            Transform cam = Camera.main.transform;
            Vector3 flatForward = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            if (flatForward.sqrMagnitude < 0.01f) flatForward = Vector3.forward;

            hudTransform.position = cam.position + flatForward * hudDistanceInFront + Vector3.up * hudHeightOffset;
            hudTransform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
            Tween.StopAll(hudTransform);
            Tween.Scale(hudTransform, Vector3.one * (hudScale * 0.82f), Vector3.one * hudScale, 0.26f, Ease.OutBack);
        }

        public void SetMenuMode(bool menuActive)
        {
            if (lastMenuActiveState == menuActive) return;
            lastMenuActiveState = menuActive;

            // Welcome lock: the player cannot walk or teleport until the broom is grabbed.
            bool locked = AsrahaTourManager.Instance != null && !AsrahaTourManager.Instance.HasStartedOnce;
            if (moveProvider != null) moveProvider.enabled = !locked;
            if (teleportProvider != null) teleportProvider.enabled = !locked;
            if (rightTeleportController != null) rightTeleportController.SetActive(!locked && !menuActive);

            bool raysWanted = menuActive && !locked;
            for (int i = 0; i < menuRays.Count; i++)
            {
                if (menuRays[i] != null) menuRays[i].enabled = raysWanted;
                if (i < menuLineVisuals.Count && menuLineVisuals[i] != null) menuLineVisuals[i].enabled = raysWanted;
            }
        }

        private void Update()
        {
            bool menuActive = AsrahaTourManager.Instance == null || !AsrahaTourManager.Instance.IsTourActive;
            SetMenuMode(menuActive);

            if (menuActive)
            {
                UpdateStartOrbAnimation();
                CheckStartOrbRaycastClick();
            }

            CheckMenuToggleButton();
        }

        private void CheckMenuToggleButton()
        {
            if (AsrahaTourManager.Instance == null) return;

            bool bPressed = IsSecondaryButtonDown(XRNode.RightHand) || IsSecondaryButtonDown(XRNode.LeftHand);
            bool justPressed = bPressed && !wasMenuTogglePressed;
            wasMenuTogglePressed = bPressed;

            if (justPressed && AsrahaTourManager.Instance.HasStartedOnce)
            {
                AsrahaTourManager.Instance.TogglePauseMenu();
            }
        }

        private static bool IsSecondaryButtonDown(XRNode node)
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            return device.isValid && device.TryGetFeatureValue(CommonUsages.secondaryButton, out bool val) && val;
        }

        private void UpdateStartOrbAnimation()
        {
            if (startOrbTransform == null || !startOrbTransform.gameObject.activeInHierarchy) return;
            float bob = Mathf.Sin(Time.time * 2.2f) * 0.06f;
            startOrbTransform.position = startOrbBasePos + Vector3.up * bob;
            startOrbTransform.Rotate(Vector3.up, 42f * Time.deltaTime, Space.World);
        }

        private void CheckStartOrbRaycastClick()
        {
            if (startOrbTransform == null || !startOrbTransform.gameObject.activeInHierarchy) return;
            if (AsrahaTourManager.Instance == null) return;

            for (int i = 0; i < menuRays.Count; i++)
            {
                XRRayInteractor ray = menuRays[i];
                if (ray == null || !ray.enabled) continue;

                bool triggerPressedNow = IsUiPressDown(ray);
                prevTriggerDown.TryGetValue(ray, out bool wasDown);
                prevTriggerDown[ray] = triggerPressedNow;

                if (triggerPressedNow && !wasDown && ray.TryGetCurrent3DRaycastHit(out RaycastHit hit))
                {
                    if (hit.transform == startOrbTransform || hit.transform.IsChildOf(startOrbTransform))
                    {
                        AsrahaTourManager.Instance.StartTour();
                        return;
                    }
                }
            }
        }

        private static bool IsUiPressDown(XRRayInteractor ray)
        {
#pragma warning disable CS0618
            if (ray.forceDeprecatedInput && ray.xrController != null)
            {
                return ray.xrController.uiPressInteractionState.active || ray.xrController.activateInteractionState.active;
            }
#pragma warning restore CS0618
            return ray.uiPressInput.ReadIsPerformed() || ray.activateInput.ReadIsPerformed();
        }

        private void DisableLegacyUiSwitcher()
        {
            UI_InteractionController legacy = FindAnyObjectByType<UI_InteractionController>();
            if (legacy != null) legacy.enabled = false;
        }

        private void SetupMenuRays()
        {
            menuRays.Clear();
            menuLineVisuals.Clear();

            GameObject leftUiObj = GameObject.Find("LeftHand UI Controller");
            if (leftUiObj != null) ConfigureRayObject(leftUiObj);

            GameObject rightUiObj = GameObject.Find("RightHand UI Controller");
            if (rightUiObj == null) rightUiObj = CreateRightHandUiController();
            if (rightUiObj != null) ConfigureRayObject(rightUiObj);
        }

        private void ConfigureRayObject(GameObject rayObj)
        {
            XRRayInteractor ray = rayObj.GetComponent<XRRayInteractor>();
            if (ray == null) return;

            ray.interactionLayers = 0;
            ray.enableUIInteraction = true;
            ray.maxRaycastDistance = 18f;
            ray.hitClosestOnly = true;

            XRInteractorLineVisual line = rayObj.GetComponent<XRInteractorLineVisual>();
            if (line != null)
            {
                line.lineWidth = 0.008f;
                line.validColorGradient = BuildRayGradient(new Color(0.35f, 0.92f, 1f, 0.95f), new Color(1f, 0.85f, 0.35f, 0.65f));
                line.invalidColorGradient = BuildRayGradient(new Color(1f, 1f, 1f, 0.35f), new Color(1f, 1f, 1f, 0.08f));
            }

            menuRays.Add(ray);
            menuLineVisuals.Add(line);
        }

        private GameObject CreateRightHandUiController()
        {
            GameObject rightParent = GameObject.Find("RightHand Parent");
            GameObject rightBase = GameObject.Find("RightHand Base Controller");
            if (rightParent == null || rightBase == null) return null;

#pragma warning disable CS0618
            ActionBasedController baseCtrl = rightBase.GetComponent<ActionBasedController>();
            if (baseCtrl == null) return null;

            GameObject go = new GameObject("RightHand UI Controller");
            go.SetActive(false);
            go.transform.SetParent(rightParent.transform, false);

            ActionBasedController uiCtrl = go.AddComponent<ActionBasedController>();
            uiCtrl.updateTrackingType = baseCtrl.updateTrackingType;
            uiCtrl.enableInputTracking = baseCtrl.enableInputTracking;
            uiCtrl.enableInputActions = baseCtrl.enableInputActions;
            uiCtrl.positionAction = baseCtrl.positionAction;
            uiCtrl.rotationAction = baseCtrl.rotationAction;
            uiCtrl.trackingStateAction = baseCtrl.trackingStateAction;
            uiCtrl.selectAction = baseCtrl.selectAction;
            uiCtrl.selectActionValue = baseCtrl.selectActionValue;
            uiCtrl.activateAction = baseCtrl.activateAction;
            uiCtrl.activateActionValue = baseCtrl.activateActionValue;
            uiCtrl.uiPressAction = baseCtrl.uiPressAction;
            uiCtrl.uiPressActionValue = baseCtrl.uiPressActionValue;
            uiCtrl.hapticDeviceAction = baseCtrl.hapticDeviceAction;
#pragma warning restore CS0618

            XRRayInteractor ray = go.AddComponent<XRRayInteractor>();
            ray.interactionManager = FindAnyObjectByType<XRInteractionManager>();
            ray.interactionLayers = 0;
            ray.enableUIInteraction = true;
            ray.maxRaycastDistance = 18f;

            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.startWidth = 0.008f;
            lr.endWidth = 0.004f;
            Shader lineShader = Shader.Find("Sprites/Default");
            if (lineShader != null) lr.sharedMaterial = new Material(lineShader);

            go.AddComponent<XRInteractorLineVisual>();
            go.SetActive(true);
            return go;
        }

        private static Gradient BuildRayGradient(Color start, Color end)
        {
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                new[] { new GradientAlphaKey(start.a, 0f), new GradientAlphaKey(end.a, 1f) });
            return g;
        }
    }
}
