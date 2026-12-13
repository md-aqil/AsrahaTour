using PrimeTween;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Curved glass welcome/pause panel that floats above the broom before the first grab
    /// and in front of the player while paused. Self-managing: polls AsrahaTourManager
    /// state, so the tour flow needs no explicit panel calls.
    /// </summary>
    public class TourGlassPanel : MonoBehaviour
    {
        public enum PanelMode
        {
            Hidden,
            Welcome,
            Paused
        }

        private const float ArcDegrees = 74f;
        private const float ArcRadius = 1.7f;
        private const float PanelHeight = 0.6f;
        private const int ArcSegments = 28;

        private static TourGlassPanel instance;

        public static TourGlassPanel EnsureInstance()
        {
            if (instance != null) return instance;
            TourGlassPanel existing = FindAnyObjectByType<TourGlassPanel>();
            if (existing != null) return instance = existing;

            GameObject go = new GameObject("TourGlassPanel");
            return go.AddComponent<TourGlassPanel>().Build();
        }

        private MeshRenderer glassRenderer;
        private Material glassMaterial;
        private TextMeshProUGUI titleText;
        private TextMeshProUGUI subtitleText;
        private TextMeshProUGUI ctaText;
        private TextMeshProUGUI hintText;

        private Transform broom;
        private Transform uiRoot;
        private PanelMode mode = PanelMode.Hidden;
        private float visibleSince;
        private Vector3 baseScale;
        private GameObject buttonsContainer;

        private TourGlassPanel Build()
        {
            instance = this;

            GameObject surface = new GameObject("GlassSurface");
            surface.transform.SetParent(transform, false);
            MeshFilter mf = surface.AddComponent<MeshFilter>();
            mf.sharedMesh = BuildCurvedMesh();
            glassRenderer = surface.AddComponent<MeshRenderer>();
            glassRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            glassRenderer.receiveShadows = false;
            glassMaterial = CreateGlassMaterial();
            glassRenderer.sharedMaterial = glassMaterial;

            GameObject ui = new GameObject("GlassUI");
            uiRoot = ui.transform;
            ui.transform.SetParent(transform, false);
            // Slightly toward the player (local +Z faces the player) so text renders crisp over the glass.
            ui.transform.localPosition = new Vector3(0f, 0f, 0.05f);
            Canvas canvas = ui.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform uiRect = ui.GetComponent<RectTransform>();
            uiRect.sizeDelta = new Vector2(880f, 330f);
            uiRect.localScale = Vector3.one * 0.00082f;

            titleText = CreateText(ui.transform, "Title", "ASRAHA VILLAGE TOUR", 64f, new Vector2(0f, 108f), new Vector2(840f, 84f));
            titleText.color = new Color(1f, 0.85f, 0.34f);
            titleText.fontStyle = FontStyles.Bold;

            subtitleText = CreateText(ui.transform, "Subtitle", "FLY  •  EXPLORE  •  DISCOVER", 34f, new Vector2(0f, 44f), new Vector2(840f, 46f));
            subtitleText.color = new Color(0.68f, 0.92f, 1f, 0.95f);

            ctaText = CreateText(ui.transform, "CallToAction", "GRAB THE BROOM TO START", 52f, new Vector2(0f, -26f), new Vector2(840f, 68f));
            ctaText.color = Color.white;
            ctaText.fontStyle = FontStyles.Bold;

            hintText = CreateText(ui.transform, "Hint", "GRIP = FLY  •  TRIGGER = THROTTLE  •  B/Y = MENU", 26f, new Vector2(0f, -102f), new Vector2(840f, 44f));
            hintText.color = new Color(0.78f, 0.88f, 1f, 0.85f);

            TourJetFlightController jet = FindAnyObjectByType<TourJetFlightController>();
            if (jet != null) broom = jet.transform;

            BuildPauseButtons();

            // Stay active for life: hiding is scale-to-zero only. Deactivating would stop
            // Update, and the panel could never wake itself up to resume the tour.
            transform.localScale = Vector3.zero;
            return this;
        }

        private static Material CreateGlassMaterial()
        {
            Shader shader = Shader.Find("AsrahaTour/GlassPanelVR");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            Material mat = new Material(shader);
            mat.SetColor("_TintColor", new Color(0.05f, 0.09f, 0.17f, 0.55f));
            mat.SetColor("_RimColor", new Color(0.55f, 0.90f, 1f));
            mat.SetColor("_IridA", new Color(0.35f, 0.85f, 1f));
            mat.SetColor("_IridB", new Color(1f, 0.80f, 0.35f));
            if (mat.HasProperty("_Opacity")) mat.SetFloat("_Opacity", 0.55f);
            return mat;
        }

        /// <summary>Builds a gently curved glass quad: a cylinder arc facing local +Z.</summary>
        private static Mesh BuildCurvedMesh()
        {
            Mesh mesh = new Mesh { name = "TourGlassCurve" };

            int cols = ArcSegments + 1;
            int rows = 2;
            var verts = new Vector3[cols * rows];
            var norms = new Vector3[cols * rows];
            var uvs = new Vector2[cols * rows];
            var tris = new int[(cols - 1) * (rows - 1) * 6];

            for (int c = 0; c < cols; c++)
            {
                float t = c / (float)(cols - 1);
                float angle = (-ArcDegrees * 0.5f + t * ArcDegrees) * Mathf.Deg2Rad;
                float x = ArcRadius * Mathf.Sin(angle);
                float z = ArcRadius * (Mathf.Cos(angle) - 1f);
                Vector3 normal = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));

                for (int r = 0; r < rows; r++)
                {
                    float v = r / (float)(rows - 1);
                    int idx = r * cols + c;
                    verts[idx] = new Vector3(x, (v - 0.5f) * PanelHeight, z);
                    norms[idx] = normal;
                    uvs[idx] = new Vector2(t, v);
                }
            }

            int tri = 0;
            for (int c = 0; c < cols - 1; c++)
            {
                for (int r = 0; r < rows - 1; r++)
                {
                    int a = r * cols + c;
                    int b = a + 1;
                    int d = a + cols;
                    int e = d + 1;
                    tris[tri++] = a; tris[tri++] = d; tris[tri++] = b;
                    tris[tri++] = b; tris[tri++] = d; tris[tri++] = e;
                }
            }

            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            return mesh;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string content, float size, Vector2 pos, Vector2 sizeDelta)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = content;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchoredPosition = pos;
            rect.sizeDelta = sizeDelta;
            return tmp;
        }

        private void Update()
        {
            PanelMode want = ResolveMode();
            if (want != mode)
            {
                TransitionTo(want);
            }

            if (mode == PanelMode.Hidden) return;

            AnimatePanel();
            AnimateTexts();
        }

        private PanelMode ResolveMode()
        {
            AsrahaTourManager manager = AsrahaTourManager.Instance;
            if (manager == null) return PanelMode.Welcome;
            if (manager.IsTourActive) return PanelMode.Hidden;
            return manager.HasStartedOnce ? PanelMode.Paused : PanelMode.Welcome;
        }

        private void TransitionTo(PanelMode next)
        {
            PanelMode previous = mode;
            mode = next;

            buttonsContainer?.SetActive(next == PanelMode.Paused);

            if (next == PanelMode.Hidden)
            {
                Tween.Scale(transform, Vector3.zero, 0.22f, Ease.InBack);
                return;
            }

            ctaText.text = next == PanelMode.Welcome ? "GRAB THE BROOM TO START" : "PAUSED — GRAB BROOM TO RESUME";
            hintText.text = next == PanelMode.Welcome
                ? "GRIP = FLY  •  TRIGGER = THROTTLE  •  B/Y = MENU"
                : "B/Y = RESUME  •  WALK FREELY WHILE PAUSED";

            if (previous == PanelMode.Hidden)
            {
                PositionPanel(next);
                baseScale = Vector3.one * 0.9f;
                transform.localScale = Vector3.zero;
                Tween.Scale(transform, baseScale, 0.42f, Ease.OutBack);
                visibleSince = Time.time;
            }
            else
            {
                PositionPanel(next);
            }
        }

        private void PositionPanel(PanelMode targetMode)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Transform camT = cam.transform;

            if (targetMode == PanelMode.Welcome && broom != null)
            {
                // Float above the broom and face the player, so the glass marks the grab target.
                Vector3 flat = Vector3.ProjectOnPlane(camT.position - broom.position, Vector3.up);
                if (flat.sqrMagnitude < 0.01f) flat = Vector3.back;
                flat.Normalize();

                Vector3 pos = broom.position + Vector3.up * 1.12f + flat * 0.12f;
                transform.position = pos;
                transform.rotation = Quaternion.LookRotation(flat, Vector3.up);
            }
            else
            {
                Vector3 flatFwd = Vector3.ProjectOnPlane(camT.forward, Vector3.up).normalized;
                if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;
                transform.position = camT.position + flatFwd * 1.35f + Vector3.up * 0.02f;
                transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);
            }
        }

        private void AnimatePanel()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Transform camT = cam.transform;

            // Gentle bob; position is set fresh every frame so the panel follows its anchor.
            float t = Time.time - visibleSince;
            float bob = Mathf.Sin(t * 1.35f) * 0.022f;

            if (mode == PanelMode.Welcome && broom != null)
            {
                // Float above the broom, facing the player even while they lean.
                Vector3 flat = Vector3.ProjectOnPlane(camT.position - broom.position, Vector3.up);
                if (flat.sqrMagnitude < 0.01f) flat = Vector3.back;
                flat.Normalize();

                transform.position = broom.position + Vector3.up * (1.12f + bob) + flat * 0.12f;
                Quaternion look = Quaternion.LookRotation(flat, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, Time.deltaTime * 3f);
            }
            else
            {
                Vector3 flatFwd = Vector3.ProjectOnPlane(camT.forward, Vector3.up).normalized;
                if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;
                transform.position = camT.position + flatFwd * 1.35f + Vector3.up * (0.02f + bob);
                transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);
            }

            if (glassMaterial != null && glassMaterial.HasProperty("_Opacity"))
            {
                glassMaterial.SetFloat("_Opacity", 0.55f + Mathf.Sin(t * 1.8f) * 0.05f);
            }
        }

        private void AnimateTexts()
        {
            if (ctaText == null) return;
            float pulse = 1f + Mathf.Sin(Time.time * 3.4f) * 0.055f;
            ctaText.rectTransform.localScale = Vector3.one * pulse;
        }

        private void BuildPauseButtons()
        {
            buttonsContainer = new GameObject("PauseButtons");
            buttonsContainer.transform.SetParent(uiRoot, false);
            var rect = buttonsContainer.AddComponent<RectTransform>();
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            buttonsContainer.SetActive(false);

            AddPauseButton("RESET TO VILLAGE", new Vector2(-260f, -158f),
                () => AsrahaTourManager.Instance?.ResetToVillageCenter());
            AddPauseButton("VIGNETTE", new Vector2(260f, -158f),
                () => AsrahaTourManager.Instance?.ToggleComfortVignette());
        }

        private void AddPauseButton(string label, Vector2 pos, Action onSelect)
        {
            GameObject b = new GameObject(label);
            b.transform.SetParent(buttonsContainer.transform, false);
            RectTransform br = b.AddComponent<RectTransform>();
            br.anchoredPosition = pos;
            br.sizeDelta = new Vector2(340f, 56f);
            var tmp = b.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 30f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.9f, 0.95f, 1f, 0.95f);
            tmp.raycastTarget = true;
            var col = b.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(0.36f, 0.06f, 0.02f);
            var interactable = b.AddComponent<XRSimpleInteractable>();
            interactable.selectEntered.AddListener(_ => onSelect?.Invoke());
        }

        private void OnDestroy()
        {
            if (glassMaterial != null) Destroy(glassMaterial);
        }
    }
}
