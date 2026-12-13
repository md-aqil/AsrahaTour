using UnityEngine;
using UnityEngine.UI;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Renders a lightweight camera-locked peripheral comfort vignette during high-speed flight.
    /// </summary>
    public class VrComfortVignette : MonoBehaviour
    {
        private const string VignettePrefKey = "AsrahaTour_Vignette";

        public static VrComfortVignette Instance { get; private set; }

        [SerializeField] private float maxComfortAlpha = 0.52f;
        [SerializeField] private float fadeSpeed = 7f;
        [SerializeField] private float turnRateThresholdDeg = 55f;
        [SerializeField] private float maxTurnRateDeg = 180f;

        private bool vignetteEnabled = true;
        private RawImage overlayImage;
        private TourJetFlightController jetController;
        private float currentComfortAlpha;
        private Quaternion prevCamRot;
        private bool hasPrevRot;

        public bool IsEnabled
        {
            get => vignetteEnabled;
            set
            {
                vignetteEnabled = value;
                PlayerPrefs.SetInt(VignettePrefKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public static VrComfortVignette EnsureInstance()
        {
            if (Instance != null) return Instance;
            VrComfortVignette existing = FindAnyObjectByType<VrComfortVignette>();
            if (existing != null) return existing;

            GameObject go = new GameObject("VrComfortVignette");
            return go.AddComponent<VrComfortVignette>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            vignetteEnabled = PlayerPrefs.GetInt(VignettePrefKey, 1) == 1;
            jetController = FindAnyObjectByType<TourJetFlightController>();
            BuildCameraOverlay();
        }

        private void LateUpdate()
        {
            if (overlayImage == null || Camera.main == null) return;

            Transform cam = Camera.main.transform;
            if (transform.parent != cam)
            {
                transform.SetParent(cam, false);
                transform.localPosition = new Vector3(0f, 0f, 0.42f);
                transform.localRotation = Quaternion.identity;
            }

            float targetComfort = 0f;
            float dt = Mathf.Max(0.001f, Time.deltaTime);
            float angularSpeed = 0f;
            if (hasPrevRot)
            {
                angularSpeed = Quaternion.Angle(prevCamRot, cam.rotation) / dt;
            }
            prevCamRot = cam.rotation;
            hasPrevRot = true;

            if (vignetteEnabled && jetController != null && jetController.IsHeld)
            {
                float speedNorm = jetController.NormalizedSpeed;
                float speedComfort = speedNorm > 0.32f
                    ? Mathf.InverseLerp(0.32f, 1f, speedNorm)
                    : 0f;
                float turnComfort = angularSpeed > turnRateThresholdDeg
                    ? Mathf.InverseLerp(turnRateThresholdDeg, maxTurnRateDeg, angularSpeed) * 0.75f
                    : 0f;
                targetComfort = Mathf.Clamp01(Mathf.Max(speedComfort, turnComfort)) * maxComfortAlpha;
            }

            currentComfortAlpha = Mathf.Lerp(currentComfortAlpha, targetComfort, dt * fadeSpeed);
            overlayImage.color = new Color(0.02f, 0.03f, 0.07f, currentComfortAlpha);
        }

        private void BuildCameraOverlay()
        {
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 500;

            RectTransform rt = GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(1.1f, 1.1f);
            rt.localScale = Vector3.one;

            GameObject imgObj = new GameObject("VignetteQuad");
            imgObj.transform.SetParent(transform, false);
            overlayImage = imgObj.AddComponent<RawImage>();
            overlayImage.raycastTarget = false;
            overlayImage.texture = CreateRadialVignetteTexture();
            overlayImage.color = new Color(0.02f, 0.03f, 0.07f, 0f);

            RectTransform imgRect = imgObj.GetComponent<RectTransform>();
            imgRect.anchorMin = Vector2.zero;
            imgRect.anchorMax = Vector2.one;
            imgRect.offsetMin = Vector2.zero;
            imgRect.offsetMax = Vector2.zero;
        }

        private static Texture2D CreateRadialVignetteTexture()
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp
            };

            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float alpha = Mathf.Pow(Mathf.InverseLerp(0.45f, 1.05f, dist), 1.8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
