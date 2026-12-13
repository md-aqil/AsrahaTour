using UnityEngine;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Dresses the village for the tour: warm golden-hour sun, gentle haze, and soft
    /// chimney-smoke plumes near the landmarks. Everything is procedural — no materials
    /// or textures to import.
    /// </summary>
    public class TourAtmosphere : MonoBehaviour
    {
        public static TourAtmosphere Instance { get; private set; }

        [Header("Golden Hour")]
        [SerializeField] private bool goldenHour = true;
        [SerializeField] private Color sunColor = new Color(1f, 0.74f, 0.47f);
        [SerializeField] private float sunIntensity = 1.15f;
        [SerializeField] private Vector2 sunAngles = new Vector2(14f, 42f);
        [SerializeField] private Color fogColor = new Color(0.85f, 0.72f, 0.56f);
        [SerializeField] private float fogStart = 60f;
        [SerializeField] private float fogEnd = 240f;

        [Header("Chimney Smoke")]
        [SerializeField] private bool chimneySmoke = true;
        [SerializeField] private int smokePlumes = 3;
        [SerializeField] private float smokeHeightAboveWaypoint = 1.6f;

        public static TourAtmosphere EnsureInstance()
        {
            if (Instance != null) return Instance;
            TourAtmosphere existing = FindAnyObjectByType<TourAtmosphere>();
            if (existing != null) return existing;

            GameObject go = new GameObject("TourAtmosphere");
            return go.AddComponent<TourAtmosphere>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (goldenHour) ApplyGoldenHour();
            if (chimneySmoke) BuildChimneySmoke();
        }

        private void ApplyGoldenHour()
        {
            Light sun = null;
            Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    sun = lights[i];
                    break;
                }
            }
            if (sun == null)
            {
                GameObject sunGo = new GameObject("Golden Hour Sun");
                sun = sunGo.AddComponent<Light>();
                sun.type = LightType.Directional;
            }

            sun.color = sunColor;
            sun.intensity = sunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(sunAngles.x, sunAngles.y, 0f);

            RenderSettings.ambientLight = new Color(0.60f, 0.50f, 0.44f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
        }

        private void BuildChimneySmoke()
        {
            TourWaypointBeacon[] waypoints = FindObjectsByType<TourWaypointBeacon>(FindObjectsSortMode.None);
            Material smokeMaterial = CreateSmokeMaterial();
            int placed = 0;
            for (int i = 0; i < waypoints.Length && placed < smokePlumes; i++)
            {
                if (waypoints[i] == null) continue;
                GameObject plume = new GameObject("ChimneySmoke" + placed);
                plume.transform.position = waypoints[i].transform.position + Vector3.up * smokeHeightAboveWaypoint;
                ConfigureSmoke(plume.AddComponent<ParticleSystem>(), smokeMaterial);
                placed++;
            }
        }

        private static void ConfigureSmoke(ParticleSystem ps, Material smokeMaterial)
        {
            ParticleSystem.MainModule main = ps.main;
            main.duration = 4f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.6f, 3.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.8f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.82f, 0.80f, 0.78f, 0.34f));
            main.maxParticles = 16;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.02f; // warm air carries smoke up

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 3.2f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.55f, 1f, 2.2f));

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.55f, 0.15f),
                    new GradientAlphaKey(0.35f, 0.6f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystemRenderer renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.material = smokeMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static Material CreateSmokeMaterial()
        {
            Shader shader = Shader.Find("Mobile/Particles/Alpha Blended");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            Material material = new Material(shader);
            material.mainTexture = CreatePuffTexture();
            material.color = Color.white;
            return material;
        }

        private static Texture2D CreatePuffTexture()
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x / (float)(size - 1)) * 2f - 1f;
                    float dy = (y / (float)(size - 1)) * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a *= a; // soft round falloff
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply(false, true);
            tex.name = "SmokePuff";
            return tex;
        }
    }
}
