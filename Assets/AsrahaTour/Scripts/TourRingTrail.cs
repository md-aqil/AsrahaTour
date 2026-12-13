using PrimeTween;
using UnityEngine;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Glowing rings along the path between consecutive waypoints. Thread a ring to hear
    /// a rising chime and see a flash — light flight skill expression over the tour.
    /// </summary>
    public class TourRingTrail : MonoBehaviour
    {
        public static TourRingTrail Instance { get; private set; }

        [SerializeField] private float ringRadius = 1.7f;
        [SerializeField] private float tubeRadius = 0.09f;
        [SerializeField] private float triggerRadius = 2.0f;
        [SerializeField] private float checkInterval = 0.15f;

        private static Mesh ringMesh;
        private static Material ringMaterial;

        private Transform[] rings;
        private bool[] passed;
        private int streak;
        private float nextCheck;
        private Material flashMaterial;

        public static TourRingTrail EnsureInstance()
        {
            if (Instance != null) return Instance;
            TourRingTrail existing = FindAnyObjectByType<TourRingTrail>();
            if (existing != null) return existing;

            GameObject go = new GameObject("TourRingTrail");
            return go.AddComponent<TourRingTrail>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            TourWaypointBeacon[] waypoints = FindObjectsByType<TourWaypointBeacon>(FindObjectsSortMode.None);
            if (waypoints.Length < 2) return;

            // Sort waypoints along a stable path: nearest-neighbour from the first one,
            // so rings connect the tour in a sensible visiting order.
            System.Collections.Generic.List<TourWaypointBeacon> ordered = new System.Collections.Generic.List<TourWaypointBeacon>();
            System.Collections.Generic.List<TourWaypointBeacon> pool = new System.Collections.Generic.List<TourWaypointBeacon>(waypoints);
            TourWaypointBeacon current = pool[0];
            ordered.Add(current);
            pool.RemoveAt(0);
            while (pool.Count > 0)
            {
                TourWaypointBeacon nearest = null;
                float best = float.MaxValue;
                foreach (var candidate in pool)
                {
                    float d = Vector3.Distance(current.transform.position, candidate.transform.position);
                    if (d < best)
                    {
                        best = d;
                        nearest = candidate;
                    }
                }
                ordered.Add(nearest);
                pool.Remove(nearest);
                current = nearest;
            }

            rings = new Transform[ordered.Count - 1];
            passed = new bool[ordered.Count - 1];
            Mesh mesh = GetRingMesh();
            Material mat = GetRingMaterial();
            for (int i = 0; i < ordered.Count - 1; i++)
            {
                Vector3 from = ordered[i].transform.position;
                Vector3 to = ordered[i + 1].transform.position;
                Vector3 mid = Vector3.Lerp(from, to, 0.5f) + Vector3.up * 0.4f;
                Vector3 dir = (to - from).normalized;
                if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;

                GameObject ring = new GameObject("TourRing" + i);
                ring.transform.position = mid;
                ring.transform.rotation = Quaternion.LookRotation(dir);
                MeshFilter mf = ring.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                MeshRenderer mr = ring.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                rings[i] = ring.transform;
            }
        }

        private void Update()
        {
            if (rings == null || Camera.main == null) return;
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + checkInterval;

            Vector3 head = Camera.main.transform.position;
            for (int i = 0; i < rings.Length; i++)
            {
                if (rings[i] == null || passed[i]) continue;
                if (Vector3.Distance(head, rings[i].position) <= triggerRadius)
                {
                    passed[i] = true;
                    streak++;
                    OnRingPassed(rings[i].gameObject, i);
                }
            }
        }

        private void OnRingPassed(GameObject ring, int index)
        {
            flashMaterial = ring.GetComponent<MeshRenderer>().material;
            Tween.StopAll(ring.transform);
            Tween.Scale(ring.transform, ring.transform.localScale * 1.18f, 0.18f, Ease.OutQuad);

            AudioSource source = ring.GetComponent<AudioSource>();
            if (source == null) source = ring.AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.playOnAwake = false;
            // Pitch rises with the streak — threading rings in a row feels rewarded.
            source.pitch = 1f + Mathf.Min(streak % 8, 7) * 0.07f;
            TourSfx.PlayUiTick(source);
        }

        private static Mesh GetRingMesh()
        {
            if (ringMesh != null) return ringMesh;

            // Procedural torus: 28 major segments × 10 minor segments.
            const int major = 28;
            const int minor = 10;
            Vector3[] verts = new Vector3[major * minor];
            Vector3[] normals = new Vector3[verts.Length];
            Vector2[] uv = new Vector2[verts.Length];
            int[] tris = new int[major * minor * 6];

            for (int i = 0; i < major; i++)
            {
                float u = i / (float)major * Mathf.PI * 2f;
                Vector3 center = new Vector3(Mathf.Cos(u), Mathf.Sin(u), 0f);
                for (int j = 0; j < minor; j++)
                {
                    float v = j / (float)minor * Mathf.PI * 2f;
                    Vector3 offset = new Vector3(Mathf.Cos(u) * Mathf.Cos(v), Mathf.Sin(u) * Mathf.Cos(v), Mathf.Sin(v));
                    int idx = i * minor + j;
                    verts[idx] = center * 1.7f + offset * 0.09f;
                    normals[idx] = offset;
                    uv[idx] = new Vector2(i / (float)major, j / (float)minor);
                }
            }
            for (int i = 0; i < major; i++)
            {
                for (int j = 0; j < minor; j++)
                {
                    int a = i * minor + j;
                    int b = ((i + 1) % major) * minor + j;
                    int c = ((i + 1) % major) * minor + (j + 1) % minor;
                    int d = i * minor + (j + 1) % minor;
                    int t = (i * minor + j) * 6;
                    tris[t] = a; tris[t + 1] = b; tris[t + 2] = c;
                    tris[t + 3] = a; tris[t + 4] = c; tris[t + 5] = d;
                }
            }
            ringMesh = new Mesh
            {
                vertices = verts,
                normals = normals,
                uv = uv,
                triangles = tris
            };
            ringMesh.RecalculateBounds();
            ringMesh.name = "TourRingTorus";
            return ringMesh;
        }

        private static Material GetRingMaterial()
        {
            if (ringMaterial != null) return ringMaterial;
            Shader shader = Shader.Find("Mobile/Particles/Additive");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            ringMaterial = new Material(shader);
            if (ringMaterial.HasProperty("_TintColor"))
            {
                ringMaterial.SetColor("_TintColor", new Color(1f, 0.82f, 0.35f, 0.75f));
            }
            else if (ringMaterial.HasProperty("_Color"))
            {
                ringMaterial.SetColor("_Color", new Color(1f, 0.82f, 0.35f, 0.75f));
            }
            return ringMaterial;
        }
    }
}
