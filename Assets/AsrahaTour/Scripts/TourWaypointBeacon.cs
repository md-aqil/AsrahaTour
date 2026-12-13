using PrimeTween;
using TMPro;
using UnityEngine;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Lightweight floating village tour landmark beacon with proximity discovery chime,
    /// camera-facing distance readout, and zero physics collider interference.
    /// </summary>
    public class TourWaypointBeacon : MonoBehaviour
    {
        [SerializeField] private string waypointTitle = "Courtyard";
        [SerializeField] private float triggerRadius = 2.6f;
        [SerializeField] private bool startVisited;
        [SerializeField] private Renderer ringRenderer;
        [SerializeField] private Renderer crystalRenderer;
        [SerializeField] private TextMeshPro labelText;

        private AudioSource audioSource;
        private Transform visualRoot;
        private Vector3 baseLocalPos;
        private bool visited;
        private float nextLabelUpdateTime;
        private MaterialPropertyBlock colorBlock;
        private GameObject shimmerColumn;
        private Renderer shimmerRenderer;
        private static Material shimmerMaterial;

        public bool IsVisited => visited;
        public string WaypointTitle => waypointTitle;

        public void Configure(string title, Renderer ring, Renderer crystal, TextMeshPro label, Transform bobRoot, bool preVisited)
        {
            waypointTitle = title;
            ringRenderer = ring;
            crystalRenderer = crystal;
            labelText = label;
            visualRoot = bobRoot;
            startVisited = preVisited;
            if (visualRoot != null) baseLocalPos = visualRoot.localPosition;
        }

        private void Start()
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0.6f;

            if (visualRoot == null) visualRoot = transform;
            baseLocalPos = visualRoot.localPosition;

            if (!startVisited && visualRoot != null) BuildShimmerColumn();

            if (startVisited)
            {
                MarkVisited(false);
            }
            else
            {
                ApplyVisualColor(new Color(0.98f, 0.78f, 0.24f, 1f));
            }
        }

        private void Update()
        {
            if (visualRoot != null)
            {
                float bob = Mathf.Sin(Time.time * 2.1f + transform.position.z) * 0.08f;
                visualRoot.localPosition = baseLocalPos + Vector3.up * bob;
                if (crystalRenderer != null)
                {
                    crystalRenderer.transform.Rotate(Vector3.up, 52f * Time.deltaTime, Space.World);
                }

                if (shimmerColumn != null && shimmerColumn.activeSelf)
                {
                    float pulse = 1f + Mathf.Sin(Time.time * 5f) * 0.25f;
                    shimmerColumn.transform.localScale = new Vector3(0.07f, pulse * 3f, 0.07f);
                }
            }

            Camera cam = Camera.main;
            if (cam == null) return;

            if (labelText != null && Time.time >= nextLabelUpdateTime)
            {
                nextLabelUpdateTime = Time.time + 0.15f;
                Vector3 toCam = labelText.transform.position - cam.transform.position;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 0.01f)
                {
                    labelText.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
                }

                float dist = Vector3.Distance(cam.transform.position, transform.position);
                labelText.text = visited
                    ? $"{waypointTitle}\n<color=#8FF7B8>VISITED</color>"
                    : $"{waypointTitle}\n<color=#FFE18A>{dist:0}m</color>";
            }

            if (!visited)
            {
                Vector3 camPos = cam.transform.position;
                float horizDist = Vector2.Distance(new Vector2(camPos.x, camPos.z), new Vector2(transform.position.x, transform.position.z));
                float vertDiff = Mathf.Abs(camPos.y - (transform.position.y + 1.0f));
                if (horizDist <= triggerRadius && vertDiff <= 2.8f)
                {
                    MarkVisited(true);
                }
            }
        }

        private void MarkVisited(bool playFeedback)
        {
            if (visited) return;
            visited = true;
            if (shimmerColumn != null) shimmerColumn.SetActive(false);
            ApplyVisualColor(new Color(0.26f, 0.88f, 0.56f, 1f));

            if (playFeedback)
            {
                TourSfx.PlayUiTick(audioSource);
                if (visualRoot != null)
                {
                    Tween.StopAll(visualRoot);
                    Tween.PunchScale(visualRoot, Vector3.one * 0.35f, 0.38f, 2);
                }
                AsrahaTourManager.Instance?.NotifyWaypointVisited();
                TourMemoryCards.Instance?.ShowFor(this);
            }
        }

        private void ApplyVisualColor(Color c)
        {
            // A MaterialPropertyBlock tints without cloning the shared material, which
            // would leak an instance per beacon and break static batching on mobile.
            colorBlock ??= new MaterialPropertyBlock();
            colorBlock.SetColor(BeaconColorId, c);
            colorBlock.SetColor(BeaconBaseColorId, c);
            if (ringRenderer != null) ringRenderer.SetPropertyBlock(colorBlock);
            if (crystalRenderer != null) crystalRenderer.SetPropertyBlock(colorBlock);
        }

        private void BuildShimmerColumn()
        {
            // A cheap vertical column above each unvisited beacon so it reads from afar.
            // It turns off once the waypoint is visited.
            if (shimmerMaterial == null)
            {
                shimmerMaterial = new Material(Shader.Find("Mobile/Particles/Additive"));
                shimmerMaterial.SetColor("_TintColor", new Color(1f, 0.85f, 0.3f, 0.45f));
            }
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(go.GetComponent<Collider>());
            go.name = "WaypointShimmer";
            go.transform.SetParent(visualRoot, false);
            go.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            go.transform.localScale = new Vector3(0.07f, 3f, 0.07f);
            shimmerRenderer = go.GetComponent<Renderer>();
            shimmerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shimmerRenderer.receiveShadows = false;
            shimmerRenderer.sharedMaterial = shimmerMaterial;
            shimmerColumn = go;
        }

        private static readonly int BeaconColorId = Shader.PropertyToID("_Color");
        private static readonly int BeaconBaseColorId = Shader.PropertyToID("_BaseColor");
    }
}
