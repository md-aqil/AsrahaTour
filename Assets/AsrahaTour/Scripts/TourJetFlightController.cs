using Ami.BroAudio;
using PrimeTween;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Jet/Broom free-roam flight controller for Asraha Tour:
    /// grab-once latch, analog trigger throttle (light pull = cruise, full pull = boost),
    /// air carving, ground cushion above the village scan, quick evade dash, haptics, and anime VFX.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    [RequireComponent(typeof(Rigidbody))]
    public class TourJetFlightController : MonoBehaviour
    {
        public enum HolsterSlot
        {
            None = 0,
            RightSide = 1,
            LeftSide = 2,
            Back = 3
        }

        [Header("Flight Tuning (Auto-Scaled by Village Area if Enabled)")]
        [SerializeField] private bool autoScaleToVillageArea = true;
        [SerializeField] private float cruiseMaxSpeed = 5.6f;
        [SerializeField] private float maxSpeed = 10.6f;
        [SerializeField] private float accelSmoothTime = 0.24f;
        [SerializeField] private float coastSmoothTime = 0.52f;
        [SerializeField] private float carveTurnRate = 4.2f;
        [SerializeField] private float flyDirSmoothSpeed = 9f;
        [SerializeField] private float bankAngle = 25f;
        [SerializeField] private float hoverCushionClearance = 0.85f;
        [SerializeField] private float evadeDashSpeed = 10.5f;
        [SerializeField] private float evadeCooldown = 2.0f;
        [SerializeField] private float triggerDeadzone = 0.08f;
        [SerializeField] private float boostThreshold = 0.76f;

        [Header("Haptics & Feedback")]
        [SerializeField] private float hoverHapticAmplitude = 0.03f;
        [SerializeField] private float boostHapticAmplitude = 0.14f;
        [SerializeField] private float hapticUpdateInterval = 0.04f;
        [SerializeField] private float boostIgnitionCooldown = 0.45f;

        [Header("Bounds & Comfort")]
        [SerializeField] private bool useInteractorForward = true;
        [SerializeField] private Vector3 tourMinBounds = new Vector3(-20f, -0.5f, -22f);
        [SerializeField] private Vector3 tourMaxBounds = new Vector3(20f, 30f, 22f);
        [SerializeField] private float boundarySoftMargin = 1.5f;
        [SerializeField] private float boundarySoftPush = 8f;

        [Header("Body Holster (Back / Side) & Recall")]
        [SerializeField] private bool floatWhenReleased = true;
        [SerializeField] private bool autoHolsterOnRelease = true;
        [SerializeField] private float autoHolsterDelay = 0.45f;
        [SerializeField] private HolsterSlot defaultHolsterSlot = HolsterSlot.RightSide;
        [SerializeField] private float autoRecallDistance = 12f;

        private XRGrabInteractable grabInteractable;
        private Rigidbody rb;
        private XROrigin xrOrigin;
        private CharacterController characterController;
        private ContinuousMoveProvider moveProvider;
        private UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity.GravityProvider gravityProvider;
        private TourAnimeVfx animeVfx;
        private TourVillageFit villageFit;

        private XRBaseInputInteractor activeInteractor;
        private AudioSource windAudioSource;
        private AudioLowPassFilter windLowPass;
        private AudioSource magicHumAudioSource;
        private AudioSource sfxAudioSource;
        private IAudioPlayer magicHumPlayer;
        private Tween recallTween;
        private GameObject holsterIndicator;
        private Renderer holsterIndicatorRenderer;

        private bool isHeld;
        private bool isHolstered;
        private bool isTriggerActivated;
        private bool wasFullBoost;
        private bool wasEvadePressed;
        private HolsterSlot activeHolsterSlot = HolsterSlot.None;
        private HolsterSlot preferredHolsterSlot = HolsterSlot.RightSide;
        private HolsterSlot hoveredHolsterSlot = HolsterSlot.None;
        private float pendingHolsterTime = -1f;
        private float smoothedBodyYaw;
        private float bodyYawVel;
        private int lastYawUpdateFrame = -1;
        private Vector3 smoothedFlyDir = Vector3.forward;
        private float smoothBank;
        private float currentThrottle;
        private float nextFlightHapticTime;
        private float nextBoostIgnitionTime;
        [Header("Walking Immersion")]
        [SerializeField] private float walkMoveSpeed = 2.3f;
        [SerializeField] private float briskMoveSpeed = 3.5f;
        [SerializeField] private float walkStepStrideMeters = 0.72f;
        [SerializeField] private float briskStepStrideMeters = 0.62f;

        private float nextCarveWhooshTime;
        private float nextEvadeTime;
        private float nextBoundaryWarnTime;
        private bool originalUseGravity = true;
        private Vector3 currentVelocity;
        private Vector3 velocitySmoothRef;
        private Vector3 prevTravelDir = Vector3.forward;
        private Vector3 initialJetPos;
        private Quaternion initialJetRot;
        private Vector3 initialOriginPos;
        private bool isBriskWalk;
        private bool wasLeftStickClickPressed;
        private bool hasGroundSample;
        private Vector3 lastGroundSamplePos;
        private float footstepDistanceAccum;
        private float currentGroundSpeed;

        public bool IsHeld => isHeld;
        public bool IsHolstered => isHolstered;
        public HolsterSlot ActiveHolsterSlot => activeHolsterSlot;
        public bool IsBoosting => isHeld && currentThrottle >= boostThreshold;
        public float TriggerThrottle => currentThrottle;
        public Vector3 CurrentVelocity => currentVelocity;
        public float CurrentSpeed => currentVelocity.magnitude;
        public float CurrentGroundSpeed => currentGroundSpeed;
        public bool IsBriskWalk => isBriskWalk;
        public float NormalizedSpeed => maxSpeed > 0f ? Mathf.Clamp01(currentVelocity.magnitude / maxSpeed) : 0f;

        private void Awake()
        {
            grabInteractable = GetComponent<XRGrabInteractable>();
            rb = GetComponent<Rigidbody>();

            if (GetComponent<ToggleGrabLatch>() == null) gameObject.AddComponent<ToggleGrabLatch>();
            if (GetComponent<TourGrabAttractVfx>() == null) gameObject.AddComponent<TourGrabAttractVfx>();
            animeVfx = GetComponent<TourAnimeVfx>();
            if (animeVfx == null) animeVfx = gameObject.AddComponent<TourAnimeVfx>();

            xrOrigin = FindAnyObjectByType<XROrigin>();
            if (xrOrigin != null)
            {
                characterController = xrOrigin.GetComponent<CharacterController>();
                moveProvider = xrOrigin.GetComponent<ContinuousMoveProvider>();
                gravityProvider = xrOrigin.GetComponent<UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity.GravityProvider>();
                if (moveProvider != null)
                {
                    moveProvider.enabled = true;
                    moveProvider.enableFly = false;
                    moveProvider.moveSpeed = walkMoveSpeed;
                    originalUseGravity = gravityProvider == null || gravityProvider.useGravity;
                }
                initialOriginPos = xrOrigin.transform.position;
            }

            initialJetPos = transform.position;
            initialJetRot = transform.rotation;

            villageFit = FindAnyObjectByType<TourVillageFit>();
            preferredHolsterSlot = defaultHolsterSlot == HolsterSlot.None ? HolsterSlot.RightSide : defaultHolsterSlot;
            if (Camera.main != null) smoothedBodyYaw = Camera.main.transform.eulerAngles.y;

            ApplyVillageScaleAndBounds();
            SetupAudioSources();
            ConfigurePhysics();
            SetupHolsterIndicator();
        }

        public void ApplyVillageScaleAndBounds()
        {
            if (villageFit == null) villageFit = FindAnyObjectByType<TourVillageFit>();
            if (villageFit == null) return;

            tourMinBounds = villageFit.RecommendedMinBounds;
            tourMaxBounds = villageFit.RecommendedMaxBounds;
            if (autoScaleToVillageArea)
            {
                cruiseMaxSpeed = villageFit.RecommendedCruiseSpeed;
                maxSpeed = villageFit.RecommendedBoostSpeed;
            }
        }

        /// <summary>
        /// Re-captures the reset anchor after the manager positions player and broom,
        /// so "reset to village center" returns to the presented grab pose, not the raw spawn.
        /// </summary>
        public void AnchorResetPoint()
        {
            if (xrOrigin != null) initialOriginPos = xrOrigin.transform.position;
            if (!isHeld && !isHolstered)
            {
                initialJetPos = transform.position;
                initialJetRot = transform.rotation;
            }
        }

        private void OnEnable()
        {
            grabInteractable.selectEntered.AddListener(OnSelectEntered);
            grabInteractable.selectExited.AddListener(OnSelectExited);
            grabInteractable.activated.AddListener(OnActivated);
            grabInteractable.deactivated.AddListener(OnDeactivated);
        }

        private void OnDisable()
        {
            grabInteractable.selectEntered.RemoveListener(OnSelectEntered);
            grabInteractable.selectExited.RemoveListener(OnSelectExited);
            grabInteractable.activated.RemoveListener(OnActivated);
            grabInteractable.deactivated.RemoveListener(OnDeactivated);
        }

        private void Update()
        {
            UpdateFlightMovement();
            UpdateWalkingImmersion();
            KeepPlayerOnMappedFloor();
            ClampOriginToTourBounds();
            UpdateHolsterHoverCue();
            UpdatePendingAutoHolster();
            UpdateAutoRecall();
        }

        private void UpdateWalkingImmersion()
        {
            if (xrOrigin == null) return;

            if (!hasGroundSample)
            {
                lastGroundSamplePos = xrOrigin.transform.position;
                hasGroundSample = true;
                return;
            }

            Vector3 originNow = xrOrigin.transform.position;
            Vector2 deltaXZ = new Vector2(originNow.x - lastGroundSamplePos.x, originNow.z - lastGroundSamplePos.z);
            float dist = deltaXZ.magnitude;
            lastGroundSamplePos = originNow;

            if (isHeld)
            {
                currentGroundSpeed = 0f;
                footstepDistanceAccum = 0f;
                wasLeftStickClickPressed = false;
                return;
            }

            // Welcome lock: no locomotion input of any kind until the broom is grabbed.
            if (AsrahaTourManager.Instance != null && !AsrahaTourManager.Instance.HasStartedOnce)
            {
                currentGroundSpeed = 0f;
                footstepDistanceAccum = 0f;
                wasLeftStickClickPressed = false;
                return;
            }

            UnityEngine.XR.InputDevice leftHand = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand);
            bool stickClick = false;
            if (leftHand.isValid)
            {
                leftHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxisClick, out stickClick);
            }

            if (stickClick && !wasLeftStickClickPressed)
            {
                isBriskWalk = !isBriskWalk;
                if (moveProvider != null)
                {
                    moveProvider.moveSpeed = isBriskWalk ? briskMoveSpeed : walkMoveSpeed;
                }
                TourSfx.PlayUiTick(sfxAudioSource);
            }
            else if (moveProvider != null)
            {
                float targetSpeed = isBriskWalk ? briskMoveSpeed : walkMoveSpeed;
                if (Mathf.Abs(moveProvider.moveSpeed - targetSpeed) > 0.05f)
                {
                    moveProvider.moveSpeed = targetSpeed;
                }
            }
            wasLeftStickClickPressed = stickClick;

            // Ignore origin teleports (e.g. reset to village entrance).
            if (dist > 1.5f)
            {
                footstepDistanceAccum = 0f;
                currentGroundSpeed = 0f;
                return;
            }

            float rawSpeed = Time.deltaTime > 0.0001f ? dist / Time.deltaTime : 0f;
            currentGroundSpeed = Mathf.Lerp(currentGroundSpeed, rawSpeed, 1f - Mathf.Exp(-12f * Time.deltaTime));

            bool isGrounded = characterController == null || !characterController.enabled || characterController.isGrounded;
            if (!isGrounded || currentGroundSpeed < 0.35f)
            {
                if (currentGroundSpeed < 0.15f) footstepDistanceAccum = 0f;
                return;
            }

            footstepDistanceAccum += dist;
            float stride = isBriskWalk ? briskStepStrideMeters : walkStepStrideMeters;
            if (footstepDistanceAccum >= stride)
            {
                footstepDistanceAccum = 0f;
                TourSfx.PlayFootstep(sfxAudioSource, isBriskWalk);
            }
        }

        private void LateUpdate()
        {
            UpdateHolsteredPose();

            // Bank the broom into turns (roll only, never pitch/yaw). LateUpdate gives
            // our roll the final word over the grab interactor's pose each frame.
            if (isHeld && bankAngle > 0f)
            {
                Vector3 e = transform.rotation.eulerAngles;
                transform.rotation = Quaternion.Euler(e.x, e.y, smoothBank);
            }
            else
            {
                smoothBank = Mathf.MoveTowardsAngle(smoothBank, 0f, 360f * Time.deltaTime);
            }
        }

        private void OnDestroy()
        {
            if (holsterIndicator != null) Destroy(holsterIndicator);
        }

        private void SetupAudioSources()
        {
            GameObject windObj = new GameObject("JetWindAudio");
            windObj.transform.SetParent(transform, false);
            windObj.SetActive(false);

            windAudioSource = windObj.AddComponent<AudioSource>();
            TourSfx.ConfigureSpatialLoop(windAudioSource, TourSfx.JetWindLoop, 1f, 16f, 0f);
            windAudioSource.volume = 0f;

            windLowPass = windObj.AddComponent<AudioLowPassFilter>();
            windLowPass.cutoffFrequency = 380f;
            windLowPass.lowpassResonanceQ = 1.0f;
            windObj.SetActive(true);

            GameObject sfxObj = new GameObject("JetSfxAudio");
            sfxObj.transform.SetParent(transform, false);
            sfxObj.SetActive(false);

            magicHumAudioSource = sfxObj.AddComponent<AudioSource>();
            TourSfx.ConfigureSpatialLoop(magicHumAudioSource, TourSfx.JetMagicHumLoop, 1f, 12f, 0f);
            magicHumAudioSource.spatialBlend = 0.25f;
            magicHumAudioSource.volume = 0f;

            sfxAudioSource = sfxObj.AddComponent<AudioSource>();
            sfxAudioSource.playOnAwake = false;
            sfxAudioSource.spatialBlend = 0.35f;
            sfxObj.SetActive(true);
        }

        private void ConfigurePhysics()
        {
            grabInteractable.movementType = XRBaseInteractable.MovementType.Instantaneous;
            if (floatWhenReleased)
            {
                rb.useGravity = false;
                rb.linearDamping = 5f;
                rb.angularDamping = 5f;
            }

            if (characterController != null)
            {
                Collider[] myColliders = GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < myColliders.Length; i++)
                {
                    if (myColliders[i] != null)
                    {
                        Physics.IgnoreCollision(myColliders[i], characterController, true);
                    }
                }
            }
        }

        private void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (AsrahaTourManager.Instance != null && !AsrahaTourManager.Instance.IsTourActive)
            {
                AsrahaTourManager.Instance.StartTour();
            }

            if (recallTween.isAlive) recallTween.Stop();

            isHeld = true;
            isHolstered = false;
            activeHolsterSlot = HolsterSlot.None;
            hoveredHolsterSlot = HolsterSlot.None;
            pendingHolsterTime = -1f;
            isTriggerActivated = false;
            wasFullBoost = false;
            activeInteractor = args.interactorObject as XRBaseInputInteractor;
            smoothedFlyDir = GetRawFlightDirection();

            rb.isKinematic = false;
            if (holsterIndicator != null) holsterIndicator.SetActive(false);

            if (moveProvider != null)
            {
                if (gravityProvider != null)
                {
                    originalUseGravity = gravityProvider.useGravity;
                    gravityProvider.useGravity = false;
                }
            }

            if (magicHumPlayer == null || !magicHumPlayer.IsActive)
            {
                magicHumPlayer = TourSfx.StartMagicHumBro(transform);
            }

            TourSfx.PlayGrab(sfxAudioSource, transform);
            TourHaptics.PlayGrabMount(activeInteractor);
        }

        private void OnSelectExited(SelectExitEventArgs args)
        {
            XRBaseInputInteractor releasedBy = activeInteractor;
            HolsterSlot dropSlot = DetectHolsterSlotUnderBroom();

            isHeld = false;
            isTriggerActivated = false;
            wasFullBoost = false;
            currentThrottle = 0f;
            activeInteractor = null;
            hoveredHolsterSlot = HolsterSlot.None;
            if (holsterIndicator != null) holsterIndicator.SetActive(false);

            if (gravityProvider != null) gravityProvider.useGravity = originalUseGravity;

            if (floatWhenReleased)
            {
                rb.useGravity = false;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
            }

            magicHumPlayer?.SetVolume(0f, 0.25f);

            if (dropSlot != HolsterSlot.None)
            {
                AttachToHolster(dropSlot, true);
                TourHaptics.PlayDetach(releasedBy);
                return;
            }

            if (autoHolsterOnRelease)
            {
                pendingHolsterTime = Time.time + autoHolsterDelay;
            }

            TourSfx.PlayDetach(sfxAudioSource, transform);
            TourHaptics.PlayDetach(releasedBy);
        }

        private void OnActivated(ActivateEventArgs args) => isTriggerActivated = true;
        private void OnDeactivated(DeactivateEventArgs args) => isTriggerActivated = false;

        private void UpdateFlightMovement()
        {
            if (xrOrigin == null) return;

            bool canMove = AsrahaTourManager.Instance == null || AsrahaTourManager.Instance.IsTourActive;
            if (!canMove)
            {
                currentThrottle = 0f;
                wasFullBoost = false;
                currentVelocity = Vector3.zero;
                UpdateFlightAudio();
                return;
            }

            float rawThrottle = ReadAnalogThrottle();
            currentThrottle = rawThrottle > 0f ? Mathf.SmoothStep(0f, 1f, rawThrottle) : 0f;
            Vector3 flyDirection = GetFlightDirection();
            float targetSpeed = ComputeTargetSpeed(currentThrottle);

            bool isFullBoost = isHeld && currentThrottle >= boostThreshold;
            if (isFullBoost && !wasFullBoost && Time.time >= nextBoostIgnitionTime)
            {
                nextBoostIgnitionTime = Time.time + boostIgnitionCooldown;
                TourSfx.PlayBoostIgnition(sfxAudioSource, transform);
                TourHaptics.PlayBoostIgnition(activeInteractor);
                animeVfx?.TriggerBoostIgnitionBurst(flyDirection);
            }
            wasFullBoost = isFullBoost || (wasFullBoost && currentThrottle > boostThreshold * 0.72f);

            if (currentThrottle > 0f)
            {
                float currentSpeed = currentVelocity.magnitude;
                Vector3 currentDir = currentSpeed > 0.25f ? currentVelocity / currentSpeed : flyDirection;
                Vector3 carvedDir = Vector3.Slerp(currentDir, flyDirection, carveTurnRate * Time.deltaTime).normalized;
                Vector3 desiredVel = carvedDir * targetSpeed;
                currentVelocity = Vector3.SmoothDamp(currentVelocity, desiredVel, ref velocitySmoothRef, accelSmoothTime);

                float dt = Mathf.Max(0.001f, Time.deltaTime);
                float turnRateDeg = Vector3.Angle(prevTravelDir, carvedDir) / dt;
                float signedTurn = Vector3.SignedAngle(prevTravelDir, carvedDir, Vector3.up);
                float bankTarget = Mathf.Clamp(signedTurn * (bankAngle / 110f), -bankAngle, bankAngle);
                smoothBank = Mathf.MoveTowardsAngle(smoothBank, bankTarget, 360f * dt);
                if (turnRateDeg > 32f && currentSpeed > 3.5f && Time.time >= nextCarveWhooshTime)
                {
                    nextCarveWhooshTime = Time.time + 0.45f;
                    float intensity = Mathf.InverseLerp(32f, 110f, turnRateDeg);
                    TourSfx.PlayCarveWhoosh(sfxAudioSource, transform, intensity);
                    TourHaptics.PlayCarveWhoosh(activeInteractor, intensity);
                }
                prevTravelDir = carvedDir;
            }
            else
            {
                currentVelocity = Vector3.SmoothDamp(currentVelocity, Vector3.zero, ref velocitySmoothRef, coastSmoothTime);
                if (currentVelocity.sqrMagnitude < 0.0004f)
                {
                    currentVelocity = Vector3.zero;
                    velocitySmoothRef = Vector3.zero;
                }
            }

            TryTriggerEvadeDash();

            // Gentle hover cushion above village terrain while flying forward.
            if (isHeld && currentVelocity.magnitude > 2.5f && currentVelocity.y < 0f && flyDirection.y > -0.45f)
            {
                float groundY = villageFit != null
                    ? villageFit.SampleGroundY(xrOrigin.transform.position, tourMinBounds.y)
                    : tourMinBounds.y;
                if (xrOrigin.transform.position.y < groundY + hoverCushionClearance)
                {
                    currentVelocity.y = Mathf.Lerp(currentVelocity.y, 0.35f, 8f * Time.deltaTime);
                }
            }

            UpdateFlightHaptics();
            UpdateFlightAudio();

            if (currentVelocity.sqrMagnitude < 0.0001f) return;

            Vector3 delta = currentVelocity * Time.deltaTime;
            if (characterController != null && characterController.enabled)
            {
                characterController.Move(delta);
            }
            else
            {
                xrOrigin.transform.position += delta;
            }

            ClampOriginToTourBounds();
        }

        private void TryTriggerEvadeDash()
        {
            if (!isHeld || activeInteractor == null)
            {
                wasEvadePressed = false;
                return;
            }

            bool isRightHand = activeInteractor.handedness == InteractorHandedness.Right
                || (activeInteractor.handedness == InteractorHandedness.None
                    && activeInteractor.name.IndexOf("Right", System.StringComparison.OrdinalIgnoreCase) >= 0);
            UnityEngine.XR.XRNode node = isRightHand ? UnityEngine.XR.XRNode.RightHand : UnityEngine.XR.XRNode.LeftHand;
            UnityEngine.XR.InputDevice device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);

            bool primaryBtn = false;
            bool stickClick = false;
            if (device.isValid)
            {
                device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out primaryBtn);
                device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxisClick, out stickClick);
            }

            bool pressedNow = primaryBtn || stickClick;
            bool justPressed = pressedNow && !wasEvadePressed;
            wasEvadePressed = pressedNow;

            if (!justPressed || Time.time < nextEvadeTime) return;

            nextEvadeTime = Time.time + evadeCooldown;
            Transform cam = Camera.main != null ? Camera.main.transform : activeInteractor.transform;
            Vector2 stick = Vector2.zero;
            if (device.isValid) device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out stick);

            Vector3 dashDir = Mathf.Abs(stick.x) > 0.25f
                ? (cam.right * Mathf.Sign(stick.x) + Vector3.up * 0.22f).normalized
                : (cam.right * 0.85f + Vector3.up * 0.32f).normalized;

            currentVelocity = Vector3.Lerp(currentVelocity, dashDir * evadeDashSpeed, 0.78f);
            TourSfx.PlayEvadeDash(sfxAudioSource, transform);
            TourHaptics.PlayEvadeDash(activeInteractor);
            animeVfx?.TriggerBoostIgnitionBurst(dashDir);
        }

        private float ReadAnalogThrottle()
        {
            if (!isHeld || activeInteractor == null) return 0f;

            float raw = 0f;
#pragma warning disable CS0618
            if (activeInteractor.forceDeprecatedInput && activeInteractor.xrController != null)
            {
                raw = activeInteractor.xrController.activateInteractionState.value;
            }
            else
#pragma warning restore CS0618
            {
                raw = activeInteractor.activateInput.ReadValue();
            }

            if (raw <= 0.001f && isTriggerActivated) raw = 1f;
            if (raw < triggerDeadzone) return 0f;
            return Mathf.InverseLerp(triggerDeadzone, 0.96f, raw);
        }

        private float ComputeTargetSpeed(float throttle)
        {
            if (!isHeld || throttle <= 0f) return 0f;

            if (throttle <= boostThreshold)
            {
                float cruiseT = boostThreshold > 0f ? throttle / boostThreshold : 0f;
                return Mathf.Lerp(1.2f, cruiseMaxSpeed, cruiseT);
            }

            float boostT = (throttle - boostThreshold) / Mathf.Max(0.01f, 1f - boostThreshold);
            return Mathf.Lerp(cruiseMaxSpeed, maxSpeed, boostT);
        }

        private void UpdateFlightHaptics()
        {
            if (!isHeld || activeInteractor == null || currentThrottle <= 0f) return;
            if (Time.time < nextFlightHapticTime) return;

            nextFlightHapticTime = Time.time + hapticUpdateInterval;
            float amp = Mathf.Lerp(hoverHapticAmplitude, boostHapticAmplitude, NormalizedSpeed);
            TourHaptics.Send(activeInteractor, amp, hapticUpdateInterval * 0.9f);
        }

        private void UpdateFlightAudio()
        {
            float speedNorm = NormalizedSpeed;
            bool audible = speedNorm > 0.025f;

            if (windAudioSource != null)
            {
                if (audible)
                {
                    if (!windAudioSource.isPlaying) windAudioSource.Play();
                    windAudioSource.volume = Mathf.Lerp(0f, 0.52f, speedNorm);
                    windAudioSource.pitch = Mathf.Lerp(0.78f, 1.44f, speedNorm);
                    if (windLowPass != null)
                    {
                        float cutoff = Mathf.Lerp(380f, IsBoosting ? 4800f : 2600f, Mathf.Pow(speedNorm, 0.85f));
                        windLowPass.cutoffFrequency = Mathf.Lerp(windLowPass.cutoffFrequency, cutoff, Time.deltaTime * 10f);
                    }
                }
                else if (windAudioSource.isPlaying)
                {
                    windAudioSource.Stop();
                }
            }

            if (magicHumPlayer != null && magicHumPlayer.IsActive)
            {
                float targetVol = isHeld ? Mathf.Lerp(0.06f, IsBoosting ? 0.34f : 0.22f, speedNorm) : 0f;
                float targetPitch = Mathf.Lerp(0.92f, IsBoosting ? 1.38f : 1.18f, speedNorm);
                magicHumPlayer.SetVolume(targetVol, 0.08f);
                magicHumPlayer.SetPitch(targetPitch, 0.08f);
                if (magicHumAudioSource != null && magicHumAudioSource.isPlaying) magicHumAudioSource.Stop();
            }
            else if (magicHumAudioSource != null)
            {
                if (isHeld && (audible || currentThrottle > 0f))
                {
                    if (!magicHumAudioSource.isPlaying) magicHumAudioSource.Play();
                    magicHumAudioSource.volume = Mathf.Lerp(0.05f, 0.25f, speedNorm);
                    magicHumAudioSource.pitch = Mathf.Lerp(0.88f, 1.35f, speedNorm);
                }
                else if (magicHumAudioSource.isPlaying)
                {
                    magicHumAudioSource.Stop();
                }
            }
        }

        private Vector3 GetRawFlightDirection()
        {
            if (useInteractorForward && activeInteractor != null) return activeInteractor.transform.forward.normalized;
            if (grabInteractable.attachTransform != null) return grabInteractable.attachTransform.forward.normalized;
            return transform.forward.normalized;
        }

        private Vector3 GetFlightDirection()
        {
            Vector3 raw = GetRawFlightDirection();
            if (smoothedFlyDir.sqrMagnitude < 0.01f)
            {
                smoothedFlyDir = raw;
            }
            else
            {
                smoothedFlyDir = Vector3.Slerp(smoothedFlyDir, raw, Time.deltaTime * flyDirSmoothSpeed).normalized;
            }
            return smoothedFlyDir;
        }

        private void SetupHolsterIndicator()
        {
            holsterIndicator = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            holsterIndicator.name = "BroomHolsterRing";
            Destroy(holsterIndicator.GetComponent<Collider>());
            holsterIndicator.transform.localScale = new Vector3(0.22f, 0.22f, 0.22f);

            Renderer rend = holsterIndicator.GetComponent<Renderer>();
            if (rend != null)
            {
                Shader shader = Shader.Find("Mobile/Particles/Additive");
                if (shader == null) shader = Shader.Find("Standard");
                Material mat = new Material(shader);
                Color ringCol = new Color(0.45f, 0.92f, 1f, 0.35f);
                if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", ringCol);
                else if (mat.HasProperty("_Color")) mat.color = ringCol;
                rend.sharedMaterial = mat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
                holsterIndicatorRenderer = rend;
            }

            holsterIndicator.SetActive(false);
        }

        private void UpdateHolsterHoverCue()
        {
            if (!isHeld || holsterIndicator == null || Camera.main == null)
            {
                if (holsterIndicator != null && holsterIndicator.activeSelf) holsterIndicator.SetActive(false);
                hoveredHolsterSlot = HolsterSlot.None;
                return;
            }

            HolsterSlot detected = DetectHolsterSlotUnderBroom();
            if (detected != hoveredHolsterSlot)
            {
                hoveredHolsterSlot = detected;
                if (detected != HolsterSlot.None)
                {
                    TourHaptics.Send(activeInteractor, 0.22f, 0.035f);
                }
            }

            if (detected == HolsterSlot.None)
            {
                if (holsterIndicator.activeSelf) holsterIndicator.SetActive(false);
                return;
            }

            GetHolsterWorldPose(detected, out Vector3 slotPos, out _);
            holsterIndicator.transform.position = slotPos;
            float pulse = 0.20f + 0.03f * Mathf.Sin(Time.time * 8f);
            holsterIndicator.transform.localScale = Vector3.one * pulse;
            if (!holsterIndicator.activeSelf) holsterIndicator.SetActive(true);
        }

        private void UpdatePendingAutoHolster()
        {
            if (isHeld || isHolstered || !autoHolsterOnRelease || pendingHolsterTime < 0f) return;
            if (Time.time < pendingHolsterTime)
            {
                // Gently settle toward the hip while the delay window runs so the dropped
                // broom doesn't float into geometry before it latches to the holster.
                GetHolsterWorldPose(preferredHolsterSlot, out Vector3 targetPos, out Quaternion targetRot);
                float settle = 1f - Mathf.Exp(-4f * Time.deltaTime);
                transform.SetPositionAndRotation(
                    Vector3.Lerp(transform.position, targetPos, settle),
                    Quaternion.Slerp(transform.rotation, targetRot, settle));
                return;
            }

            pendingHolsterTime = -1f;
            AttachToHolster(preferredHolsterSlot, true);
        }

        private void UpdateHolsteredPose()
        {
            if (!isHolstered || isHeld || recallTween.isAlive || Camera.main == null) return;

            GetHolsterWorldPose(activeHolsterSlot, out Vector3 pos, out Quaternion rot);
            // Smooth-follow instead of hard-locking, so head bob doesn't jitter the broom.
            float follow = 1f - Mathf.Exp(-16f * Time.deltaTime);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, pos, follow),
                Quaternion.Slerp(transform.rotation, rot, follow));
        }

        public void AttachToHolster(HolsterSlot slot, bool smoothGlide)
        {
            if (slot == HolsterSlot.None) slot = HolsterSlot.RightSide;

            isHolstered = true;
            activeHolsterSlot = slot;
            preferredHolsterSlot = slot;
            pendingHolsterTime = -1f;

            rb.isKinematic = true;
            TourSfx.PlayUiTick(sfxAudioSource);

            GetHolsterWorldPose(slot, out Vector3 targetPos, out Quaternion targetRot);
            if (recallTween.isAlive) recallTween.Stop();

            if (smoothGlide)
            {
                recallTween = Tween.Position(transform, targetPos, 0.26f, Ease.OutCubic)
                    .OnComplete(() =>
                    {
                        if (isHolstered && !isHeld)
                        {
                            GetHolsterWorldPose(activeHolsterSlot, out Vector3 p, out Quaternion r);
                            transform.SetPositionAndRotation(p, r);
                        }
                    });
                Tween.Rotation(transform, targetRot, 0.26f, Ease.OutCubic);
            }
            else
            {
                transform.SetPositionAndRotation(targetPos, targetRot);
            }
        }

        private HolsterSlot DetectHolsterSlotUnderBroom()
        {
            if (Camera.main == null) return HolsterSlot.None;

            Vector3 probePos = activeInteractor != null
                ? activeInteractor.transform.position
                : transform.position;
            Transform cam = Camera.main.transform;

            GetHolsterWorldPose(HolsterSlot.Back, out Vector3 backPos, out _);
            GetHolsterWorldPose(HolsterSlot.RightSide, out Vector3 rightPos, out _);
            GetHolsterWorldPose(HolsterSlot.LeftSide, out Vector3 leftPos, out _);

            float dBack = Vector3.Distance(probePos, backPos);
            float dRight = Vector3.Distance(probePos, rightPos);
            float dLeft = Vector3.Distance(probePos, leftPos);

            // Check natural behind-shoulder / behind-neck reach as well as exact Back socket radius.
            Quaternion flatYaw = Quaternion.Euler(0f, cam.eulerAngles.y, 0f);
            Vector3 localToCam = Quaternion.Inverse(flatYaw) * (probePos - cam.position);
            if (dBack <= 0.36f || (localToCam.z < -0.14f && localToCam.y > -0.46f && Mathf.Abs(localToCam.x) < 0.38f))
            {
                return HolsterSlot.Back;
            }

            if (dRight <= 0.32f && dRight <= dLeft) return HolsterSlot.RightSide;
            if (dLeft <= 0.32f) return HolsterSlot.LeftSide;

            return HolsterSlot.None;
        }

        private void GetHolsterWorldPose(HolsterSlot slot, out Vector3 pos, out Quaternion rot)
        {
            Transform cam = Camera.main != null ? Camera.main.transform : xrOrigin != null ? xrOrigin.transform : transform;
            if (lastYawUpdateFrame != Time.frameCount)
            {
                lastYawUpdateFrame = Time.frameCount;
                smoothedBodyYaw = Mathf.SmoothDampAngle(smoothedBodyYaw, cam.eulerAngles.y, ref bodyYawVel, 0.14f);
            }
            Quaternion yawRot = Quaternion.Euler(0f, smoothedBodyYaw, 0f);

            switch (slot)
            {
                case HolsterSlot.Back:
                    pos = cam.position + yawRot * new Vector3(0.06f, -0.26f, -0.28f);
                    rot = yawRot * Quaternion.Euler(62f, 22f, 0f) * initialJetRot;
                    break;
                case HolsterSlot.LeftSide:
                    // Snug against the hip, just behind the hand-swing line, angled slightly outward.
                    pos = cam.position + yawRot * new Vector3(-0.22f, -0.42f, -0.06f);
                    rot = yawRot * Quaternion.Euler(22f, -14f, 6f) * initialJetRot;
                    break;
                case HolsterSlot.RightSide:
                default:
                    pos = cam.position + yawRot * new Vector3(0.22f, -0.42f, -0.06f);
                    rot = yawRot * Quaternion.Euler(22f, 14f, -6f) * initialJetRot;
                    break;
            }
        }

        private void ClampOriginToTourBounds()
        {
            if (xrOrigin == null) return;
            Vector3 pos = xrOrigin.transform.position;

            // Soft push-back: when the player approaches a boundary while moving toward
            // it, steer velocity inward so the edge feels like a soft wall instead of a
            // hard teleport bump. The hard clamp below remains the final safety net.
            Vector3 softPush = Vector3.zero;
            if (boundarySoftMargin > 0f)
            {
                if (pos.x > tourMaxBounds.x - boundarySoftMargin && currentVelocity.x > 0f)
                    softPush.x = -boundarySoftPush * Mathf.Clamp01(Mathf.InverseLerp(tourMaxBounds.x - boundarySoftMargin, tourMaxBounds.x, pos.x));
                if (pos.x < tourMinBounds.x + boundarySoftMargin && currentVelocity.x < 0f)
                    softPush.x = boundarySoftPush * Mathf.Clamp01(Mathf.InverseLerp(tourMinBounds.x + boundarySoftMargin, tourMinBounds.x, pos.x));
                if (pos.z > tourMaxBounds.z - boundarySoftMargin && currentVelocity.z > 0f)
                    softPush.z = -boundarySoftPush * Mathf.Clamp01(Mathf.InverseLerp(tourMaxBounds.z - boundarySoftMargin, tourMaxBounds.z, pos.z));
                if (pos.z < tourMinBounds.z + boundarySoftMargin && currentVelocity.z < 0f)
                    softPush.z = boundarySoftPush * Mathf.Clamp01(Mathf.InverseLerp(tourMinBounds.z + boundarySoftMargin, tourMinBounds.z, pos.z));
                if (pos.y > tourMaxBounds.y - boundarySoftMargin && currentVelocity.y > 0f)
                    softPush.y = -boundarySoftPush * Mathf.Clamp01(Mathf.InverseLerp(tourMaxBounds.y - boundarySoftMargin, tourMaxBounds.y, pos.y));
                if (pos.y < tourMinBounds.y + boundarySoftMargin && currentVelocity.y < 0f)
                    softPush.y = boundarySoftPush * Mathf.Clamp01(Mathf.InverseLerp(tourMinBounds.y + boundarySoftMargin, tourMinBounds.y, pos.y));
                currentVelocity += softPush * Time.deltaTime;
            }

            Vector3 clamped = new Vector3(
                Mathf.Clamp(pos.x, tourMinBounds.x, tourMaxBounds.x),
                Mathf.Clamp(pos.y, tourMinBounds.y, tourMaxBounds.y),
                Mathf.Clamp(pos.z, tourMinBounds.z, tourMaxBounds.z)
            );

            bool needsClamp = pos.x < tourMinBounds.x - 0.02f || pos.x > tourMaxBounds.x + 0.02f
                || pos.y < tourMinBounds.y - 0.02f || pos.y > tourMaxBounds.y + 0.02f
                || pos.z < tourMinBounds.z - 0.02f || pos.z > tourMaxBounds.z + 0.02f;

            if (needsClamp)
            {
                bool wasEnabled = characterController != null && characterController.enabled;
                if (wasEnabled) characterController.enabled = false;
                xrOrigin.transform.position = clamped;
                if (wasEnabled) characterController.enabled = true;

                if (currentVelocity.magnitude > 2f && Time.time >= nextBoundaryWarnTime)
                {
                    nextBoundaryWarnTime = Time.time + 0.55f;
                    TourSfx.PlayBoundaryWarning(sfxAudioSource);
                    TourHaptics.PlayBoundaryBump(activeInteractor);
                }
            }
        }

        private void KeepPlayerOnMappedFloor()
        {
            if (isHeld || xrOrigin == null || villageFit == null) return;

            Vector3 pos = xrOrigin.transform.position;
            float floorY = villageFit.SampleGroundY(pos, tourMinBounds.y);
            if (pos.y < floorY - 0.75f)
            {
                bool wasEnabled = characterController != null && characterController.enabled;
                if (wasEnabled) characterController.enabled = false;
                xrOrigin.transform.position = new Vector3(pos.x, floorY + 0.15f, pos.z);
                if (wasEnabled) characterController.enabled = true;
            }
        }

        private void UpdateAutoRecall()
        {
            if (isHeld || isHolstered || recallTween.isAlive || pendingHolsterTime >= 0f || Camera.main == null) return;
            Transform cam = Camera.main.transform;
            if (Vector3.Distance(transform.position, cam.position) > autoRecallDistance)
            {
                AttachToHolster(preferredHolsterSlot, true);
            }
        }

        public void ResetToStart()
        {
            if (recallTween.isAlive) recallTween.Stop();
            currentVelocity = Vector3.zero;
            velocitySmoothRef = Vector3.zero;
            currentThrottle = 0f;
            isTriggerActivated = false;
            wasFullBoost = false;
            isHolstered = false;
            activeHolsterSlot = HolsterSlot.None;
            pendingHolsterTime = -1f;

            if (xrOrigin != null)
            {
                bool wasEnabled = characterController != null && characterController.enabled;
                if (wasEnabled) characterController.enabled = false;
                xrOrigin.transform.position = initialOriginPos;
                if (wasEnabled) characterController.enabled = true;
            }

            if (!isHeld)
            {
                rb.isKinematic = false;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                transform.SetPositionAndRotation(initialJetPos, initialJetRot);
            }
        }
    }
}
