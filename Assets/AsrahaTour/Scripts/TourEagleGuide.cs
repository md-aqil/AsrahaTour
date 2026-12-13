using UnityEngine;

namespace AsrahaTour.VR
{
    /// <summary>
    /// A golden eagle that leads the tour: it glides toward the next unvisited waypoint,
    /// circles above it when reached, and re-targets as beacons are visited. Wayfinding
    /// you can follow with your eyes instead of hunting HUD distances.
    /// </summary>
    public class TourEagleGuide : MonoBehaviour
    {
        public static TourEagleGuide Instance { get; private set; }

        [SerializeField] private float glideSpeed = 9f;
        [SerializeField] private float circleSpeed = 1.4f;
        [SerializeField] private float circleRadius = 1.4f;
        [SerializeField] private float arriveDistance = 7f;
        [SerializeField] private float hoverHeight = 1.4f;
        [SerializeField] private float flapSpeed = 5.5f;

        private Transform eagle;
        private Transform wingL;
        private Transform wingR;
        private TourWaypointBeacon target;
        private TourWaypointBeacon[] waypoints;
        private float circlePhase;
        private float flapPhase;
        private Vector3 lastPosition;

        public static TourEagleGuide EnsureInstance()
        {
            if (Instance != null) return Instance;
            TourEagleGuide existing = FindAnyObjectByType<TourEagleGuide>();
            if (existing != null) return existing;

            GameObject go = new GameObject("TourEagleGuide");
            return go.AddComponent<TourEagleGuide>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            BuildEagle();
            lastPosition = eagle.position;
        }

        private void BuildEagle()
        {
            GameObject root = new GameObject("Eagle");
            eagle = root.transform;

            Material mat = new Material(Shader.Find("Unlit/Color"));
            mat.color = new Color(0.14f, 0.09f, 0.06f);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(eagle, false);
            body.transform.localScale = new Vector3(0.2f, 0.14f, 0.6f);
            SetMat(body, mat);

            wingL = CreateWing(eagle, mat, -1f);
            wingR = CreateWing(eagle, mat, 1f);
        }

        private static Transform CreateWing(Transform parent, Material mat, float side)
        {
            GameObject wing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(wing.GetComponent<Collider>());
            wing.transform.SetParent(parent, false);
            wing.transform.localPosition = new Vector3(side * 0.42f, 0f, 0f);
            wing.transform.localScale = new Vector3(0.62f, 0.03f, 0.26f);
            SetMat(wing, mat);
            return wing.transform;
        }

        private static void SetMat(GameObject go, Material mat)
        {
            Renderer r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = mat;
        }

        private void Update()
        {
            if (eagle == null) return;

            RetargetIfNeeded();
            flapPhase += flapSpeed * Time.deltaTime;
            float flap = Mathf.Sin(flapPhase) * 32f;
            if (wingL != null) wingL.localRotation = Quaternion.Euler(0f, 0f, flap);
            if (wingR != null) wingR.localRotation = Quaternion.Euler(0f, 0f, -flap);

            if (target != null)
            {
                Vector3 anchor = target.transform.position + Vector3.up * hoverHeight;
                float dist = Vector3.Distance(eagle.position, anchor);
                if (dist > arriveDistance)
                {
                    Vector3 dir = (anchor - eagle.position).normalized;
                    eagle.position += dir * glideSpeed * Time.deltaTime;
                    if (dir.sqrMagnitude > 0.001f) eagle.rotation = Quaternion.LookRotation(dir, Vector3.up);
                }
                else
                {
                    circlePhase += circleSpeed * Time.deltaTime;
                    Vector3 circle = anchor + new Vector3(Mathf.Cos(circlePhase) * circleRadius, Mathf.Sin(circlePhase * 2f) * 0.25f, Mathf.Sin(circlePhase) * circleRadius);
                    Vector3 toCircle = circle - eagle.position;
                    if (toCircle.sqrMagnitude > 0.0001f)
                    {
                        eagle.position = Vector3.MoveTowards(eagle.position, circle, circleSpeed * circleRadius * 2f * Time.deltaTime + 0.5f * Time.deltaTime);
                        eagle.rotation = Quaternion.LookRotation(toCircle.normalized, Vector3.up);
                    }
                }
            }
            lastPosition = eagle.position;
        }

        private void RetargetIfNeeded()
        {
            bool needsTarget = target == null || target.IsVisited;
            if (!needsTarget) return;

            if (waypoints == null || waypoints.Length == 0)
            {
                waypoints = FindObjectsByType<TourWaypointBeacon>(FindObjectsSortMode.None);
            }

            Transform player = Camera.main != null ? Camera.main.transform : null;
            TourWaypointBeacon best = null;
            float bestDist = float.MaxValue;
            foreach (var wp in waypoints)
            {
                if (wp == null || wp.IsVisited) continue;
                float d = player != null ? Vector3.Distance(player.position, wp.transform.position) : 0f;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = wp;
                }
            }
            target = best;

            if (target == null && waypoints.Length > 0)
            {
                // Tour complete: circle high above the first waypoint.
                circlePhase += Time.deltaTime;
                Vector3 anchor = waypoints[0].transform.position + Vector3.up * 6f;
                Vector3 circle = anchor + new Vector3(Mathf.Cos(circlePhase) * 3f, 0f, Mathf.Sin(circlePhase) * 3f);
                eagle.position = Vector3.MoveTowards(eagle.position, circle, glideSpeed * Time.deltaTime);
            }
        }
    }
}
