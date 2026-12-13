using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Converts an XRGrabInteractable to grab-once toggle mode: pressing Grip once attaches it
    /// until Grip is pressed a second time, with a short re-grab cooldown to prevent same-frame re-attach.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class ToggleGrabLatch : MonoBehaviour, IXRSelectFilter
    {
        [Tooltip("When enabled, grabbing once keeps this object attached until the player presses Grip again.")]
        [SerializeField] private bool latchOnGrab = true;
        [SerializeField] private float regrabCooldownSeconds = 0.25f;

        private XRGrabInteractable grabInteractable;
        private readonly Dictionary<XRBaseInputInteractor, XRBaseInputInteractor.InputTriggerType> savedTriggerModes =
            new Dictionary<XRBaseInputInteractor, XRBaseInputInteractor.InputTriggerType>();
        private readonly Dictionary<XRBaseInputInteractor, float> pendingRestoreTimes =
            new Dictionary<XRBaseInputInteractor, float>();
        private readonly Dictionary<IXRSelectInteractor, float> regrabBlockedUntil =
            new Dictionary<IXRSelectInteractor, float>();
        private readonly List<XRBaseInputInteractor> restoreScratch = new List<XRBaseInputInteractor>();

        public bool canProcess => isActiveAndEnabled;

        private void Awake()
        {
            grabInteractable = GetComponent<XRGrabInteractable>();
        }

        private void OnEnable()
        {
            if (grabInteractable == null) return;
            grabInteractable.selectFilters.Add(this);
            grabInteractable.selectEntered.AddListener(OnSelectEntered);
            grabInteractable.selectExited.AddListener(OnSelectExited);
        }

        private void OnDisable()
        {
            if (grabInteractable != null)
            {
                grabInteractable.selectFilters.Remove(this);
                grabInteractable.selectEntered.RemoveListener(OnSelectEntered);
                grabInteractable.selectExited.RemoveListener(OnSelectExited);
            }

            RestoreAllSavedTriggers();
        }

        private void Update()
        {
            if (pendingRestoreTimes.Count == 0) return;

            restoreScratch.Clear();
            float now = Time.unscaledTime;
            foreach (var pair in pendingRestoreTimes)
            {
                XRBaseInputInteractor interactor = pair.Key;
                if (interactor == null)
                {
                    restoreScratch.Add(interactor);
                    continue;
                }

                if (!interactor.logicalSelectState.isPerformed && now >= pair.Value)
                {
                    restoreScratch.Add(interactor);
                }
            }

            for (int i = 0; i < restoreScratch.Count; i++)
            {
                XRBaseInputInteractor interactor = restoreScratch[i];
                pendingRestoreTimes.Remove(interactor);
                if (interactor != null && savedTriggerModes.TryGetValue(interactor, out var originalMode))
                {
                    if (!grabInteractable.isSelected || !grabInteractable.interactorsSelecting.Contains(interactor))
                    {
                        interactor.selectActionTrigger = originalMode;
                    }
                    savedTriggerModes.Remove(interactor);
                }
            }
        }

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (interactor == null) return true;

            if (regrabBlockedUntil.TryGetValue(interactor, out float blockedUntil))
            {
                if (Time.unscaledTime < blockedUntil) return false;
                regrabBlockedUntil.Remove(interactor);
            }
            return true;
        }

        private void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (!latchOnGrab) return;

            if (args.interactorObject is XRBaseInputInteractor inputInteractor)
            {
                pendingRestoreTimes.Remove(inputInteractor);
                if (!savedTriggerModes.ContainsKey(inputInteractor))
                {
                    savedTriggerModes[inputInteractor] = inputInteractor.selectActionTrigger;
                }
                inputInteractor.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.Toggle;
            }
        }

        private void OnSelectExited(SelectExitEventArgs args)
        {
            if (args.interactorObject != null)
            {
                regrabBlockedUntil[args.interactorObject] = Time.unscaledTime + regrabCooldownSeconds;
            }

            if (args.interactorObject is XRBaseInputInteractor inputInteractor &&
                savedTriggerModes.ContainsKey(inputInteractor))
            {
                pendingRestoreTimes[inputInteractor] = Time.unscaledTime + 0.08f;
            }
        }

        private void RestoreAllSavedTriggers()
        {
            foreach (var pair in savedTriggerModes)
            {
                if (pair.Key != null) pair.Key.selectActionTrigger = pair.Value;
            }
            savedTriggerModes.Clear();
            pendingRestoreTimes.Clear();
            regrabBlockedUntil.Clear();
        }
    }
}
