using UnityEngine;
using UnityEngine.XR;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Attract VFX that marks the broom as the grab target before the tour starts:
    /// two tilted orbiting sparkle streams, a pulsing floor ring, a soft rising beam,
    /// and a one-shot burst when the broom is grabbed. Self-managing: active whenever
    /// the tour is not running.
    /// </summary>
    [DisallowMultipleComponent]
    public class TourGrabAttractVfx : MonoBehaviour
    {
        private ParticleSystem orbitA;
        private ParticleSystem orbitB;
        private ParticleSystem floorRing;
        private ParticleSystem burstPs;
        private ParticleSystem.EmissionModule orbitAEmission;
        private ParticleSystem.EmissionModule orbitBEmission;
        private ParticleSystem.EmissionModule floorRingEmission;
        private Transform orbitPivotA;
        private Transform orbitPivotB;
        private MeshRenderer beamRenderer;
        private Material beamMaterial;
        private Texture2D glowTex;

        private bool attractActive;
        private float beamPhase;

        // Proximity reaction: sparkles brighten when a hand hovers near the broom.
        private float proximityRadius = 0.5f;
        private float proximityEmissionA = 28f;
        private float proximityEmissionB = 24f;
        private float currentOrbitARate = 10f;
        private float currentOrbitBRate = 8f;

        private void Awake()
        {
            glowTex = CreateGlowTexture();
            BuildOrbit("AttractOrbitA", 0.42f, 34f, out orbitA, out orbitAEmission, out orbitPivotA, new Vector3(16f, 0f, 8f));
            BuildOrbit("AttractOrbitB", 0.30f, -52f, out orbitB, out orbitBEmission, out orbitPivotB, new Vector3(-14f, 0f, 20f));
            BuildFloorRing();
            BuildBeam();
            BuildBurst();

            SetAttract(true);
        }

        private void Update()
        {
            bool want = AsrahaTourManager.Instance == null || !AsrahaTourManager.Instance.IsTourActive;
            if (want != attractActive)
            {
                if (!want) PlayGrabBurst();
                SetAttract(want);
            }

            if (!attractActive) return;

            // The tall beam marks the grab target before the first grab only; during pause
            // the broom rests on the hip, where a floor-to-sky column would look wrong.
            bool welcome = AsrahaTourManager.Instance == null || !AsrahaTourManager.Instance.HasStartedOnce;
            if (beamRenderer != null) beamRenderer.enabled = welcome;

            // Rotate the orbit pivots so the sparkle streams wind around the broom.
            float dt = Time.deltaTime;
            orbitPivotA.Rotate(Vector3.up, 118f * dt, Space.Self);
            orbitPivotB.Rotate(-Vector3.up, 86f * dt, Space.Self);

            UpdateProximity();

            beamPhase += dt;
            if (beamMaterial != null)
            {
                float pulse = 0.16f + 0.07f * Mathf.Sin(beamPhase * 2.1f);
                beamMaterial.SetColor("_TintColor", new Color(0.55f, 0.85f, 1f, pulse));
            }
            if (beamRenderer != null && Camera.main != null)
            {
                // Billboard the beam around Y so it reads as a soft glowing column.
                Vector3 toCam = Camera.main.transform.position - transform.position;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 0.001f)
                {
                    beamRenderer.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
                }
            }
        }

        private void UpdateProximity()
        {
            // Brighten the sparkle streams when a hand hovers near the broom, so the
            // grab target "reaches back" as the player reaches for it.
            bool handNear = false;
            foreach (XRNode node in new[] { XRNode.LeftHand, XRNode.RightHand })
            {
                InputDevice device = InputDevices.GetDeviceAtXRNode(node);
                if (device.isValid && device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 handPos))
                {
                    if (Vector3.Distance(handPos, transform.position) < proximityRadius)
                    {
                        handNear = true;
                        break;
                    }
                }
            }

            float targetA = handNear ? proximityEmissionA : 10f;
            float targetB = handNear ? proximityEmissionB : 8f;
            currentOrbitARate = Mathf.MoveTowards(currentOrbitARate, targetA, 22f * Time.deltaTime);
            currentOrbitBRate = Mathf.MoveTowards(currentOrbitBRate, targetB, 22f * Time.deltaTime);
            orbitAEmission.rateOverTime = currentOrbitARate;
            orbitBEmission.rateOverTime = currentOrbitBRate;
        }

        public void SetAttract(bool on)
        {
            attractActive = on;
            orbitAEmission.rateOverTime = on ? 10f : 0f;
            orbitBEmission.rateOverTime = on ? 8f : 0f;
            floorRingEmission.rateOverTime = on ? 9f : 0f;
            if (beamRenderer != null) beamRenderer.enabled = on;
        }

        public void PlayGrabBurst()
        {
            if (burstPs == null) return;
            burstPs.transform.position = transform.position;
            burstPs.Emit(26);
        }

        private void BuildOrbit(
            string name,
            float radius,
            float tiltDegrees,
            out ParticleSystem ps,
            out ParticleSystem.EmissionModule emission,
            out Transform pivot,
            Vector3 tilt)
        {
            pivot = new GameObject(name + "Pivot").transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.Euler(tilt);

            GameObject go = new GameObject(name);
            go.transform.SetParent(pivot, false);
            ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.010f, 0.024f);
            main.startSpeed = 0f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.86f, 0.45f, 0.85f),
                new Color(0.55f, 0.90f, 1f, 0.8f));
            main.maxParticles = 80;

            emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.radiusThickness = 0.05f;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.25f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = grad;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.4f, 1f, 1f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = CreateAdditiveMaterial();
        }

        private void BuildFloorRing()
        {
            GameObject go = new GameObject("AttractFloorRing");
            go.transform.SetParent(transform, false);
            floorRing = go.AddComponent<ParticleSystem>();
            var main = floorRing.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startSpeed = 0.35f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.6f, 0.9f, 1f, 0.30f),
                new Color(1f, 0.85f, 0.4f, 0.26f));
            main.maxParticles = 48;

            floorRingEmission = floorRing.emission;
            floorRingEmission.rateOverTime = 0f;

            var shape = floorRing.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.55f;
            shape.radiusThickness = 0.08f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var colOverLife = floorRing.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.5f, 0.3f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = grad;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = CreateAdditiveMaterial();
        }

        private void BuildBeam()
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(go.GetComponent<Collider>());
            go.name = "AttractBeam";
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            go.transform.localScale = new Vector3(0.5f, 1.7f, 1f);

            beamRenderer = go.GetComponent<MeshRenderer>();
            beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beamRenderer.receiveShadows = false;
            beamMaterial = CreateBeamMaterial();
            beamRenderer.sharedMaterial = beamMaterial;
        }

        private void BuildBurst()
        {
            GameObject go = new GameObject("AttractBurst");
            go.transform.SetParent(transform, false);
            burstPs = go.AddComponent<ParticleSystem>();
            var main = burstPs.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 4.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.028f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.95f, 0.8f, 0.9f),
                new Color(0.6f, 0.92f, 1f, 0.85f));
            main.maxParticles = 40;

            var emission = burstPs.emission;
            emission.rateOverTime = 0f;

            var shape = burstPs.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            var colOverLife = burstPs.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = grad;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = CreateAdditiveMaterial();
        }

        private Material CreateAdditiveMaterial()
        {
            Shader shader = Shader.Find("Mobile/Particles/Additive");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            Material mat = new Material(shader);
            if (mat.HasProperty("_MainTex")) mat.mainTexture = glowTex;
            if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", new Color(0.8f, 0.92f, 1f, 0.85f));
            return mat;
        }

        private Material CreateBeamMaterial()
        {
            Shader shader = Shader.Find("Mobile/Particles/Additive");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            Material mat = new Material(shader);
            if (mat.HasProperty("_MainTex")) mat.mainTexture = CreateBeamTexture();
            if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", new Color(0.55f, 0.85f, 1f, 0.18f));
            return mat;
        }

        private static Texture2D CreateGlowTexture()
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                name = "AttractGlowTex"
            };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (size - 1f)) * 2f - 1f;
                    float ny = (y / (size - 1f)) * 2f - 1f;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float alpha = Mathf.Pow(Mathf.Clamp01(1f - dist), 2.2f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateBeamTexture()
        {
            const int w = 8, h = 64;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                name = "AttractBeamTex"
            };
            for (int y = 0; y < h; y++)
            {
                float v = y / (h - 1f);
                // Bright at the broom (bottom), fading as the beam rises.
                float vertical = Mathf.Pow(1f - v, 1.6f);
                for (int x = 0; x < w; x++)
                {
                    float u = (x / (w - 1f)) * 2f - 1f;
                    float across = Mathf.Pow(Mathf.Clamp01(1f - u * u), 1.4f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, vertical * across));
                }
            }
            tex.Apply();
            return tex;
        }

        private void OnDestroy()
        {
            if (beamMaterial != null) Destroy(beamMaterial);
            if (glowTex != null) Destroy(glowTex);
        }
    }
}
