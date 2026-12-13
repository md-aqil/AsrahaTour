using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Renders VR-safe anime flying effects for the Asraha Tour jet flyer:
    /// peripheral speed-line cone, boost sonic ring, tail energy ribbons, and magic sparks.
    /// </summary>
    public class TourAnimeVfx : MonoBehaviour
    {
        [Header("Speed Lines (Peripheral Cone)")]
        [SerializeField] private float speedLineActivationThreshold = 0.28f;
        [SerializeField] private float speedLineAheadDistance = 8.5f;
        [SerializeField] private float speedLineRingRadius = 3.55f;
        [SerializeField] private float maxSpeedLinesPerSecond = 34f;

        [Header("Jet Tail Effects")]
        [SerializeField] private bool autoDetectTailFromMesh = true;
        [SerializeField] private Vector3 fallbackLocalTailOffset = new Vector3(0f, 0.75f, 0f);
        [SerializeField] private Color primaryAnimeColor = new Color(0.68f, 0.94f, 1f, 0.72f);
        [SerializeField] private Color accentGoldColor = new Color(1f, 0.88f, 0.56f, 0.78f);

        [Header("Low-Altitude Ground Wake")]
        [SerializeField] private float groundWakeMaxHeight = 2.6f;
        [SerializeField] private float groundWakeMinSpeed = 2.6f;

        private TourJetFlightController flightController;
        private TourVillageFit villageFit;
        private Transform tailAnchor;
        private Vector3 smoothedConeDir = Vector3.forward;
        private float smoothedRibbonWidth;
        private float smoothedSparkRate;
        private float smoothedSpeedLineRate;
        private ParticleSystem speedLinesPs;
        private ParticleSystem.EmissionModule speedLinesEmission;
        private ParticleSystem.MainModule speedLinesMain;
        private ParticleSystemRenderer speedLinesRenderer;

        private ParticleSystem tailSparksPs;
        private ParticleSystem.EmissionModule tailSparksEmission;
        private ParticleSystem.MainModule tailSparksMain;

        private ParticleSystem boostRingPs;
        private ParticleSystem groundWakePs;
        private ParticleSystem.EmissionModule groundWakeEmission;
        private ParticleSystem.MainModule groundWakeMain;
        private TrailRenderer leftRibbon;
        private TrailRenderer rightRibbon;
        private Gradient cruiseCyanGrad;
        private Gradient boostGoldGrad;

        private static Material cachedStreakMat;
        private static Material cachedGlowMat;
        private static Texture2D cachedStreakTex;
        private static Texture2D cachedGlowTex;

        private void Awake()
        {
            flightController = GetComponent<TourJetFlightController>();
            villageFit = FindAnyObjectByType<TourVillageFit>();
            SetupTailAnchor();
            SetupTailRibbons();
            SetupTailSparks();
            SetupBoostRing();
            SetupGroundWake();
            SetupSpeedLines();
        }

        private void OnEnable()
        {
            if (speedLinesPs != null) speedLinesPs.gameObject.SetActive(true);
            if (boostRingPs != null) boostRingPs.gameObject.SetActive(true);
            if (groundWakePs != null) groundWakePs.gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            if (speedLinesPs != null) speedLinesPs.gameObject.SetActive(false);
            if (boostRingPs != null) boostRingPs.gameObject.SetActive(false);
            if (groundWakePs != null) groundWakePs.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (speedLinesPs != null) Destroy(speedLinesPs.gameObject);
            if (boostRingPs != null) Destroy(boostRingPs.gameObject);
            if (groundWakePs != null) Destroy(groundWakePs.gameObject);
        }

        private void LateUpdate()
        {
            if (flightController == null) return;

            bool holstered = flightController.IsHolstered;
            float speedNorm = holstered ? 0f : flightController.NormalizedSpeed;
            bool isBoosting = !holstered && flightController.IsBoosting;
            Vector3 velocity = holstered ? Vector3.zero : flightController.CurrentVelocity;

            UpdateSpeedLines(speedNorm, isBoosting, velocity);
            UpdateTailEffects(holstered, speedNorm, isBoosting);
            UpdateGroundWake(holstered, speedNorm, isBoosting, velocity);
        }

        public void TriggerBoostIgnitionBurst(Vector3 flyDirection)
        {
            if (boostRingPs == null || flightController == null || flightController.IsHolstered) return;

            Transform cam = Camera.main != null ? Camera.main.transform : transform;
            Vector3 dir = flyDirection.sqrMagnitude > 0.01f ? flyDirection.normalized : cam.forward;
            boostRingPs.transform.position = cam.position + dir * 3.6f;
            boostRingPs.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            boostRingPs.Emit(14);

            if (tailSparksPs != null) tailSparksPs.Emit(10);
        }

        private void UpdateSpeedLines(float speedNorm, bool isBoosting, Vector3 velocity)
        {
            if (speedLinesPs == null || Camera.main == null) return;

            Transform cam = Camera.main.transform;
            Vector3 travelDir = velocity.sqrMagnitude > 0.5f ? velocity.normalized : cam.forward;
            Vector3 targetConeDir = Vector3.Slerp(cam.forward, travelDir, 0.65f).normalized;
            smoothedConeDir = smoothedConeDir.sqrMagnitude > 0.01f
                ? Vector3.Slerp(smoothedConeDir, targetConeDir, Time.deltaTime * 6.5f).normalized
                : targetConeDir;

            speedLinesPs.transform.position = cam.position + smoothedConeDir * speedLineAheadDistance;
            speedLinesPs.transform.rotation = Quaternion.LookRotation(-smoothedConeDir, cam.up);

            float activeNorm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(speedLineActivationThreshold, 1f, speedNorm));
            float targetRate = activeNorm <= 0.001f
                ? 0f
                : Mathf.Pow(activeNorm, 1.4f) * maxSpeedLinesPerSecond * (isBoosting ? 1.15f : 0.72f);
            smoothedSpeedLineRate = Mathf.Lerp(smoothedSpeedLineRate, targetRate, Time.deltaTime * 6f);
            speedLinesEmission.rateOverTime = smoothedSpeedLineRate;

            if (smoothedSpeedLineRate <= 0.05f) return;

            speedLinesMain.startSpeed = new ParticleSystem.MinMaxCurve(
                Mathf.Lerp(10f, 16f, activeNorm),
                Mathf.Lerp(15f, 22f, activeNorm));
            speedLinesRenderer.lengthScale = Mathf.Lerp(1.8f, 3.6f, activeNorm);
            speedLinesMain.startColor = Color.Lerp(
                new Color(0.86f, 0.96f, 1f, 0.07f),
                isBoosting ? new Color(1f, 0.92f, 0.72f, 0.24f) : new Color(0.76f, 0.96f, 1f, 0.18f),
                activeNorm);
        }

        private void UpdateTailEffects(bool holstered, float speedNorm, bool isBoosting)
        {
            bool emitTail = !holstered && speedNorm > 0.10f;
            float targetWidth = emitTail ? Mathf.Lerp(0.003f, isBoosting ? 0.013f : 0.008f, speedNorm) : 0f;
            smoothedRibbonWidth = Mathf.Lerp(smoothedRibbonWidth, targetWidth, Time.deltaTime * 8f);

            if (leftRibbon != null)
            {
                leftRibbon.emitting = emitTail && smoothedRibbonWidth > 0.001f;
                leftRibbon.time = Mathf.Lerp(0.18f, isBoosting ? 0.42f : 0.30f, speedNorm);
                leftRibbon.widthMultiplier = smoothedRibbonWidth;
                if (cruiseCyanGrad != null && boostGoldGrad != null)
                {
                    leftRibbon.colorGradient = isBoosting ? boostGoldGrad : cruiseCyanGrad;
                }
            }

            if (rightRibbon != null)
            {
                rightRibbon.emitting = emitTail && smoothedRibbonWidth > 0.001f;
                rightRibbon.time = Mathf.Lerp(0.16f, isBoosting ? 0.36f : 0.26f, speedNorm);
                rightRibbon.widthMultiplier = smoothedRibbonWidth * 0.82f;
            }

            if (tailSparksPs != null)
            {
                float targetSparkRate = emitTail ? Mathf.Lerp(4f, isBoosting ? 20f : 11f, speedNorm) : 0f;
                smoothedSparkRate = Mathf.Lerp(smoothedSparkRate, targetSparkRate, Time.deltaTime * 7f);
                tailSparksEmission.rateOverTime = smoothedSparkRate;
                tailSparksMain.startSpeed = Mathf.Lerp(1.0f, isBoosting ? 3.8f : 2.6f, speedNorm);
            }
        }

        private void UpdateGroundWake(bool holstered, float speedNorm, bool isBoosting, Vector3 velocity)
        {
            if (groundWakePs == null || villageFit == null) return;

            float horizSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            if (holstered || !flightController.IsHeld || horizSpeed < groundWakeMinSpeed)
            {
                groundWakeEmission.rateOverTime = 0f;
                return;
            }

            Vector3 broomPos = transform.position;
            float floorY = villageFit.SampleGroundY(broomPos, broomPos.y - 10f);
            float clearance = broomPos.y - floorY;

            if (clearance < 0f || clearance > groundWakeMaxHeight)
            {
                groundWakeEmission.rateOverTime = 0f;
                return;
            }

            float proximity = 1f - Mathf.Clamp01(clearance / groundWakeMaxHeight);
            groundWakePs.transform.position = new Vector3(broomPos.x, floorY + 0.08f, broomPos.z);
            groundWakeEmission.rateOverTime = proximity * Mathf.Lerp(4f, isBoosting ? 18f : 11f, speedNorm);
            groundWakeMain.startSpeed = Mathf.Lerp(0.6f, 2.1f, proximity * speedNorm);
        }

        private void SetupTailAnchor()
        {
            Transform existing = transform.Find("AnimeTailAnchor");
            if (existing != null)
            {
                tailAnchor = existing;
                return;
            }

            GameObject anchorObj = new GameObject("AnimeTailAnchor");
            anchorObj.transform.SetParent(transform, false);
            anchorObj.transform.localPosition = ComputeTailLocalPosition();
            tailAnchor = anchorObj.transform;
        }

        private Vector3 ComputeTailLocalPosition()
        {
            if (!autoDetectTailFromMesh) return fallbackLocalTailOffset;

            MeshFilter mf = GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return fallbackLocalTailOffset;

            Bounds b = mf.sharedMesh.bounds;
            Vector3 size = b.size;
            Vector3 attachLocal = Vector3.zero;
            var grab = GetComponent<XRGrabInteractable>();
            if (grab != null && grab.attachTransform != null)
            {
                attachLocal = transform.InverseTransformPoint(grab.attachTransform.position);
            }

            int axis = size.x >= size.y && size.x >= size.z ? 0 : (size.y >= size.z ? 1 : 2);
            Vector3 endA = b.center;
            Vector3 endB = b.center;
            endA[axis] = b.min[axis];
            endB[axis] = b.max[axis];

            Vector3 meshLocalTail = Vector3.Distance(mf.transform.TransformPoint(endA), transform.TransformPoint(attachLocal))
                                  >= Vector3.Distance(mf.transform.TransformPoint(endB), transform.TransformPoint(attachLocal))
                ? endA
                : endB;

            return transform.InverseTransformPoint(mf.transform.TransformPoint(meshLocalTail));
        }

        private void SetupTailRibbons()
        {
            cruiseCyanGrad = new Gradient();
            cruiseCyanGrad.SetKeys(
                new[] { new GradientColorKey(primaryAnimeColor, 0f), new GradientColorKey(new Color(0.68f, 0.94f, 1f, 0f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.42f, 0.14f), new GradientAlphaKey(0f, 1f) });

            boostGoldGrad = new Gradient();
            boostGoldGrad.SetKeys(
                new[] { new GradientColorKey(new Color(0.96f, 0.98f, 1f), 0f), new GradientColorKey(accentGoldColor, 0.35f), new GradientColorKey(new Color(1f, 0.78f, 0.38f, 0f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.56f, 0.12f), new GradientAlphaKey(0f, 1f) });

            leftRibbon = CreateRibbon("AnimeRibbon_Cyan", new Vector3(-0.026f, 0f, 0f), primaryAnimeColor, new Color(0.68f, 0.94f, 1f, 0f));
            rightRibbon = CreateRibbon("AnimeRibbon_Gold", new Vector3(0.026f, 0f, 0f), accentGoldColor, new Color(1f, 0.88f, 0.56f, 0f));
        }

        private TrailRenderer CreateRibbon(string name, Vector3 localOffset, Color startCol, Color endCol)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(tailAnchor, false);
            go.transform.localPosition = localOffset;

            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.28f;
            tr.minVertexDistance = 0.015f;
            tr.numCornerVertices = 4;
            tr.numCapVertices = 2;
            tr.widthCurve = new AnimationCurve(
                new Keyframe(0f, 0.25f),
                new Keyframe(0.18f, 1f),
                new Keyframe(1f, 0f));
            tr.widthMultiplier = 0.008f;
            tr.emitting = false;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.sharedMaterial = GetGlowMaterial();

            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(startCol, 0f), new GradientColorKey(endCol, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.45f, 0.14f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;
            return tr;
        }

        private void SetupTailSparks()
        {
            GameObject go = new GameObject("AnimeTailSparks");
            go.transform.SetParent(tailAnchor, false);
            tailSparksPs = go.AddComponent<ParticleSystem>();
            tailSparksMain = tailSparksPs.main;
            tailSparksMain.loop = true;
            tailSparksMain.playOnAwake = true;
            tailSparksMain.simulationSpace = ParticleSystemSimulationSpace.World;
            tailSparksMain.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
            tailSparksMain.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.020f);
            tailSparksMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.9f, 0.6f, 0.52f),
                new Color(0.72f, 0.95f, 1f, 0.48f));
            tailSparksMain.maxParticles = 96;

            tailSparksEmission = tailSparksPs.emission;
            tailSparksEmission.rateOverTime = 0f;

            var shape = tailSparksPs.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.08f;

            var sizeOverLife = tailSparksPs.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            var noise = tailSparksPs.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 1.1f;
            noise.scrollSpeed = 0.4f;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = 1.25f;
            psr.velocityScale = 0.04f;
            psr.sharedMaterial = GetStreakMaterial();
        }

        private void SetupSpeedLines()
        {
            GameObject go = new GameObject("AnimeSpeedLines");
            speedLinesPs = go.AddComponent<ParticleSystem>();
            speedLinesMain = speedLinesPs.main;
            speedLinesMain.loop = true;
            speedLinesMain.playOnAwake = true;
            speedLinesMain.simulationSpace = ParticleSystemSimulationSpace.World;
            speedLinesMain.startLifetime = new ParticleSystem.MinMaxCurve(0.30f, 0.50f);
            speedLinesMain.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.009f);
            speedLinesMain.startSpeed = 14f;
            speedLinesMain.maxParticles = 96;

            speedLinesEmission = speedLinesPs.emission;
            speedLinesEmission.rateOverTime = 0f;

            var shape = speedLinesPs.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = speedLineRingRadius;
            shape.radiusThickness = 0.22f;

            var colOverLife = speedLinesPs.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient fadeGrad = new Gradient();
            fadeGrad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(primaryAnimeColor, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.28f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = fadeGrad;

            speedLinesRenderer = go.GetComponent<ParticleSystemRenderer>();
            speedLinesRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            speedLinesRenderer.lengthScale = 2.6f;
            speedLinesRenderer.velocityScale = 0.06f;
            speedLinesRenderer.sharedMaterial = GetStreakMaterial();
        }

        private void SetupBoostRing()
        {
            GameObject go = new GameObject("AnimeBoostRingBurst");
            boostRingPs = go.AddComponent<ParticleSystem>();
            var main = boostRingPs.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.44f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.010f, 0.020f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.96f, 0.85f, 0.36f),
                new Color(0.75f, 0.95f, 1f, 0.34f));
            main.maxParticles = 48;

            var emission = boostRingPs.emission;
            emission.rateOverTime = 0f;

            var shape = boostRingPs.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 1.65f;
            shape.radiusThickness = 0.08f;

            var colOverLife = boostRingPs.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(primaryAnimeColor, 1f) },
                new[] { new GradientAlphaKey(0.65f, 0f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = grad;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = 1.8f;
            psr.velocityScale = 0.04f;
            psr.sharedMaterial = GetStreakMaterial();
        }

        private void SetupGroundWake()
        {
            GameObject go = new GameObject("AnimeGroundWake");
            groundWakePs = go.AddComponent<ParticleSystem>();
            groundWakeMain = groundWakePs.main;
            groundWakeMain.loop = true;
            groundWakeMain.playOnAwake = true;
            groundWakeMain.simulationSpace = ParticleSystemSimulationSpace.World;
            groundWakeMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            groundWakeMain.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            groundWakeMain.startSpeed = 1.1f;
            groundWakeMain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.95f, 0.90f, 0.78f, 0.14f),
                new Color(0.80f, 0.94f, 1f, 0.12f));
            groundWakeMain.maxParticles = 36;

            groundWakeEmission = groundWakePs.emission;
            groundWakeEmission.rateOverTime = 0f;

            var shape = groundWakePs.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.75f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var colOverLife = groundWakePs.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.2f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = grad;

            var noise = groundWakePs.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 1.2f;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = GetGlowMaterial();
        }

        private static Material GetStreakMaterial()
        {
            if (cachedStreakMat != null) return cachedStreakMat;
            cachedStreakTex ??= CreateStreakTexture();
            cachedStreakMat = CreateAdditiveParticleMaterial(cachedStreakTex);
            return cachedStreakMat;
        }

        private static Material GetGlowMaterial()
        {
            if (cachedGlowMat != null) return cachedGlowMat;
            cachedGlowTex ??= CreateGlowTexture();
            cachedGlowMat = CreateAdditiveParticleMaterial(cachedGlowTex);
            return cachedGlowMat;
        }

        private static Material CreateAdditiveParticleMaterial(Texture2D tex)
        {
            Shader shader = Shader.Find("Mobile/Particles/Additive");
            if (shader == null) shader = Shader.Find("Legacy Shaders/Particles/Additive");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            Material mat = new Material(shader) { mainTexture = tex };
            if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", Color.white);
            return mat;
        }

        private static Texture2D CreateStreakTexture()
        {
            const int w = 64;
            const int h = 16;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
            {
                float ny = (y / (float)(h - 1)) * 2f - 1f;
                float edgeY = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(ny)), 2.2f);
                for (int x = 0; x < w; x++)
                {
                    float nx = x / (float)(w - 1);
                    float taperX = Mathf.Sin(Mathf.PI * nx);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, edgeY * Mathf.Pow(taperX, 0.7f)));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateGlowTexture()
        {
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - dist), 2f)));
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
