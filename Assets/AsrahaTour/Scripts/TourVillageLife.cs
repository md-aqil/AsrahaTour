using UnityEngine;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Wakes the village: a small procedural bird flock that scatters from the player,
    /// an optional animated fox (glTFast-imported model under Resources), and spatial
    /// creature sounds (rooster, crows, songbirds, far-off dog) synthesized in TourSfx
    /// style so no audio assets are required.
    /// </summary>
    public class TourVillageLife : MonoBehaviour
    {
        public static TourVillageLife Instance { get; private set; }

        [Header("Bird Flock")]
        [SerializeField] private int birdCount = 6;
        [SerializeField] private float orbitRadius = 9f;
        [SerializeField] private float orbitHeight = 6.5f;
        [SerializeField] private float orbitSpeed = 0.55f;
        [SerializeField] private float scatterRadius = 6f;
        [SerializeField] private float scatterSpeedBoost = 2.2f;
        [SerializeField] private float scatterCalmTime = 5f;

        [Header("Creature Sound Cadence (Seconds)")]
        [SerializeField] private Vector2 songbirdInterval = new Vector2(4f, 11f);
        [SerializeField] private Vector2 crowInterval = new Vector2(22f, 48f);
        [SerializeField] private Vector2 dogInterval = new Vector2(28f, 65f);
        [SerializeField] private float roosterRepeat = 95f;
        [SerializeField] private float voiceMinDistance = 9f;
        [SerializeField] private float voiceMaxDistance = 18f;

        private const int VoicePoolSize = 3;

        private Transform flockCenter;
        private BirdState[] birds;
        private AudioSource[] voices;
        private float nextSongbird;
        private float nextCrow;
        private float nextDog;
        private float nextRoosterCrow;
        private Transform listener;

        private class BirdState
        {
            public Transform body;
            public float phase;
            public float flapPhase;
            public float radiusMul;
            public float heightMul;
            public float panicLeft;
            public float flapSpeed;
        }

        public static TourVillageLife EnsureInstance()
        {
            if (Instance != null) return Instance;
            TourVillageLife existing = FindAnyObjectByType<TourVillageLife>();
            if (existing != null) return existing;

            GameObject go = new GameObject("TourVillageLife");
            return go.AddComponent<TourVillageLife>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            BuildFlock();
            BuildVoices();
            SpawnFox();

            nextSongbird = Random.Range(2f, 6f);
            nextCrow = Random.Range(8f, 20f);
            nextDog = Random.Range(15f, 40f);
        }

        /// <summary>Rooster announces the morning once, then occasionally all tour long.</summary>
        public void AnnounceMorning()
        {
            PlaySpatial(TourSfx.RoosterCrow, 0.9f, 1f, 2.5f);
            nextRoosterCrow = Time.time + roosterRepeat;
        }

        private void BuildFlock()
        {
            TourVillageFit fit = FindAnyObjectByType<TourVillageFit>();
            Vector3 center = fit != null ? fit.WorldBounds.center : Vector3.zero;
            GameObject flockGo = new GameObject("BirdFlock");
            flockGo.transform.position = new Vector3(center.x, center.y + orbitHeight, center.z);
            flockCenter = flockGo.transform;

            Material birdMat = new Material(Shader.Find("Unlit/Color"));
            birdMat.color = new Color(0.07f, 0.07f, 0.09f);

            birds = new BirdState[birdCount];
            for (int i = 0; i < birdCount; i++)
            {
                GameObject bird = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(bird.GetComponent<Collider>());
                bird.name = "Bird" + i;
                bird.transform.SetParent(flockCenter, false);
                bird.transform.localScale = new Vector3(0.5f, 0.1f, 0.2f);
                Renderer r = bird.GetComponent<Renderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.sharedMaterial = birdMat;

                birds[i] = new BirdState
                {
                    body = bird.transform,
                    phase = (i / (float)birdCount) * Mathf.PI * 2f,
                    flapPhase = Random.Range(0f, Mathf.PI * 2f),
                    radiusMul = Random.Range(0.75f, 1.25f),
                    heightMul = Random.Range(0.8f, 1.3f),
                    flapSpeed = Random.Range(9f, 13f)
                };
            }
        }

        private void BuildVoices()
        {
            voices = new AudioSource[VoicePoolSize];
            for (int i = 0; i < VoicePoolSize; i++)
            {
                GameObject go = new GameObject("CreatureVoice" + i);
                go.transform.SetParent(transform, false);
                AudioSource src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0.85f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 3f;
                src.maxDistance = 45f;
                voices[i] = src;
            }
        }

        private void SpawnFox()
        {
            // Optional glTFast-imported model; if missing, the sky flock still carries the life.
            GameObject fox = Resources.Load<GameObject>("Fox");
            if (fox == null) return;
            GameObject spawned = Instantiate(fox, flockCenter.position + Vector3.down * (orbitHeight - 0.9f), Quaternion.identity);
            spawned.name = "VillageFox";
            TryPlayIdle(spawned);
        }

        private static void TryPlayIdle(GameObject fox)
        {
            Animation legacy = fox.GetComponentInChildren<Animation>();
            if (legacy != null && legacy.clip != null)
            {
                legacy.Play();
                return;
            }
            Animator animator = fox.GetComponentInChildren<Animator>();
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                animator.Play("Survey");
            }
        }

        private void Update()
        {
            if (Camera.main != null) listener = Camera.main.transform;
            UpdateBirds();
            ScheduleCreatureSounds();
        }

        private void UpdateBirds()
        {
            if (flockCenter == null) return;
            for (int i = 0; i < birds.Length; i++)
            {
                BirdState b = birds[i];
                if (b.body == null) continue;

                if (listener != null)
                {
                    float dist = Vector3.Distance(listener.position, b.body.position);
                    if (dist < scatterRadius && b.panicLeft <= 0f) b.panicLeft = scatterCalmTime;
                }
                if (b.panicLeft > 0f) b.panicLeft -= Time.deltaTime;
                float panic01 = Mathf.Clamp01(b.panicLeft / scatterCalmTime);

                float speed = orbitSpeed * (1f + scatterSpeedBoost * panic01);
                b.phase += speed * Time.deltaTime;
                b.flapPhase += b.flapSpeed * (1f + panic01) * Time.deltaTime;

                float ang = b.phase + i * 0.7f;
                float radius = orbitRadius * b.radiusMul * (1f + 0.5f * panic01);
                b.body.position = flockCenter.position + new Vector3(
                    Mathf.Cos(ang) * radius,
                    Mathf.Sin(b.phase * 1.7f) * 0.8f * b.heightMul,
                    Mathf.Sin(ang) * radius);
                Vector3 heading = new Vector3(-Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                b.body.rotation = Quaternion.LookRotation(heading, Vector3.up);
                b.body.localScale = new Vector3(0.5f, Mathf.Lerp(0.06f, 0.34f, (Mathf.Sin(b.flapPhase) + 1f) * 0.5f), 0.2f);
            }
        }

        private void ScheduleCreatureSounds()
        {
            if (listener == null) return;

            if (Time.time >= nextSongbird)
            {
                nextSongbird = Time.time + Random.Range(songbirdInterval.x, songbirdInterval.y);
                PlaySpatial(TourSfx.SongbirdChirp, Random.Range(0.45f, 0.75f), Random.Range(0.85f, 1.25f), Random.Range(2.5f, 5f));
            }

            if (Time.time >= nextCrow)
            {
                nextCrow = Time.time + Random.Range(crowInterval.x, crowInterval.y);
                PlayCrowCawSequence();
            }

            if (Time.time >= nextDog)
            {
                nextDog = Time.time + Random.Range(dogInterval.x, dogInterval.y);
                PlayDogBarkSequence();
            }

            if (nextRoosterCrow > 0f && Time.time >= nextRoosterCrow)
            {
                nextRoosterCrow = Time.time + roosterRepeat;
                PlaySpatial(TourSfx.RoosterCrow, 0.9f, 1f, 3f);
            }
        }

        private void PlayCrowCawSequence()
        {
            int caws = Random.Range(2, 4);
            Vector3 spot = RandomSpot(voiceMinDistance) + Vector3.up * Random.Range(4f, 8f);
            for (int i = 0; i < caws; i++)
            {
                PlaySpatialDelayedAt(TourSfx.CrowCaw, 0.7f, spot + Random.insideUnitSphere * 1.5f, Random.Range(0.92f, 1.1f), i * Random.Range(0.28f, 0.4f));
            }
        }

        private void PlayDogBarkSequence()
        {
            int barks = Random.Range(2, 4);
            Vector3 spot = RandomSpot(voiceMinDistance * 0.7f) + Vector3.up * 1f;
            for (int i = 0; i < barks; i++)
            {
                PlaySpatialDelayedAt(TourSfx.DogBark, 0.8f, spot + Random.insideUnitSphere * 1.5f, Random.Range(0.85f, 1f), i * Random.Range(0.22f, 0.32f));
            }
        }

        private void PlaySpatial(AudioClip clip, float volume, float pitch = 1f, float height = 3f)
        {
            if (listener == null) return;
            PlaySpatialDelayedAt(clip, volume, RandomSpot(voiceMinDistance) + Vector3.up * height, pitch, 0f);
        }

        private void PlaySpatialDelayedAt(AudioClip clip, float volume, Vector3 position, float pitch, float delay)
        {
            if (clip == null || listener == null) return;
            AudioSource src = voices[Random.Range(0, voices.Length)];
            if (src.isPlaying) return; // voice busy — skip this call; the cadence continues
            src.transform.position = position;
            src.pitch = pitch;
            src.clip = clip;
            src.volume = volume;
            if (delay > 0.01f) src.PlayDelayed(delay);
            else src.Play();
        }

        private Vector3 RandomSpot(float distance)
        {
            Vector2 circle = Random.insideUnitCircle.normalized * Random.Range(distance * 0.7f, distance);
            return listener.position + new Vector3(circle.x, 0f, circle.y);
        }
    }
}
