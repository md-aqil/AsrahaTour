using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Centralizes VR haptic feedback for jet flight, grab/detach, boost ignition, and boundaries.
    /// </summary>
    public static class TourHaptics
    {
        public static void Send(XRBaseInputInteractor interactor, float amplitude, float duration)
        {
            if (interactor == null || amplitude <= 0f || duration <= 0f) return;
            interactor.SendHapticImpulse(Mathf.Clamp01(amplitude), duration);
        }

        public static void PlayGrabMount(XRBaseInputInteractor interactor) => Send(interactor, 0.58f, 0.085f);
        public static void PlayDetach(XRBaseInputInteractor interactor) => Send(interactor, 0.25f, 0.055f);
        public static void PlayBoostIgnition(XRBaseInputInteractor interactor) => Send(interactor, 0.75f, 0.12f);
        public static void PlayEvadeDash(XRBaseInputInteractor interactor) => Send(interactor, 0.65f, 0.09f);
        public static void PlayCarveWhoosh(XRBaseInputInteractor interactor, float intensity) => Send(interactor, Mathf.Lerp(0.06f, 0.24f, Mathf.Clamp01(intensity)), 0.045f);
        public static void PlayBoundaryBump(XRBaseInputInteractor interactor) => Send(interactor, 0.42f, 0.09f);
    }
}
