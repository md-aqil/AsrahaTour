using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Floating world-space "memory card" that appears over a waypoint when it is first
    /// visited: landmark title + a short story of the place. Stories live in the editable
    /// table below — replace the defaults with real Asraha memories.
    /// </summary>
    public class TourMemoryCards : MonoBehaviour
    {
        public static TourMemoryCards Instance { get; private set; }

        [System.Serializable]
        public struct Memory
        {
            public string title;
            [TextArea(2, 6)] public string story;
        }

        [SerializeField] private float cardVisibleSeconds = 10f;
        [SerializeField] private float hoverHeight = 2.3f;

        private Memory[] memories =
        {
            new Memory
            {
                title = "Rooftop Overlook",
                story = "From this ledge the whole valley opens up — every rooftop, every orchard row. The elders say you can count all of Asraha's homes from here at sunset."
            },
            new Memory
            {
                title = "North Street",
                story = "Warm bread once travelled this lane every morning, and children raced the school bell between the stone walls. Listen — some mornings you can still hear the echoes."
            },
            new Memory
            {
                title = "Entrance Lane",
                story = "Willow shade marks the way in. Generations arrived down this path with sacks and stories, and left the same way — with promises to return."
            },
            new Memory
            {
                title = "Central Courtyard",
                story = "The heart of the village: evening gatherings, wedding drums, winter fires. Whatever happened anywhere in Asraha, it was decided here first."
            }
        };

        private Canvas cardCanvas;
        private CanvasGroup cardGroup;
        private TextMeshProUGUI titleText;
        private TextMeshProUGUI storyText;
        private RectTransform cardRect;
        private Tween alphaTween;
        private float hideAtTime;
        private bool showing;
        private AudioSource chimeSource;
        private AudioSource narrationSource;

        public static TourMemoryCards EnsureInstance()
        {
            if (Instance != null) return Instance;
            TourMemoryCards existing = FindAnyObjectByType<TourMemoryCards>();
            if (existing != null) return existing;

            GameObject go = new GameObject("TourMemoryCards");
            return go.AddComponent<TourMemoryCards>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            chimeSource = gameObject.AddComponent<AudioSource>();
            chimeSource.playOnAwake = false;
            chimeSource.spatialBlend = 0f;

            narrationSource = gameObject.AddComponent<AudioSource>();
            narrationSource.playOnAwake = false;
            narrationSource.spatialBlend = 0f;
            narrationSource.volume = 1f;

            BuildCard();
            cardCanvas.gameObject.SetActive(false);
        }

        public void ShowFor(TourWaypointBeacon beacon)
        {
            if (beacon == null || titleText == null) return;

            Memory memory = FindMemory(beacon.WaypointTitle);
            transform.position = beacon.transform.position + Vector3.up * hoverHeight;
            titleText.text = memory.title.ToUpper();
            storyText.text = memory.story;

            Tween.StopAll(cardGroup);
            cardCanvas.gameObject.SetActive(true);
            cardGroup.alpha = 0f;
            cardRect.localScale = Vector3.one * 0.86f;
            alphaTween = Tween.Alpha(cardGroup, 1f, 0.45f);
            Tween.Scale(cardRect, Vector3.one, 0.5f, Ease.OutBack);

            TourSfx.PlayMemoryChime(chimeSource);
            PlayNarration(memory.title);
            hideAtTime = Time.time + cardVisibleSeconds;
            showing = true;
        }

        /// <summary>
        /// Plays Assets/AsrahaTour/Resources/Narration/&lt;TitleNoSpaces&gt; if a clip exists.
        /// Missing clips fall back silently to the on-card text.
        /// </summary>
        private void PlayNarration(string waypointTitle)
        {
            string key = waypointTitle.Replace(" ", "").Replace("/", "").Replace("-", "");
            AudioClip clip = Resources.Load<AudioClip>("Narration/" + key);
            if (clip == null) return;
            narrationSource.pitch = 1f;
            narrationSource.Stop();
            narrationSource.PlayOneShot(clip);
        }

        private void Update()
        {
            if (!showing && cardCanvas != null && cardCanvas.gameObject.activeSelf && cardGroup.alpha <= 0.01f)
            {
                cardCanvas.gameObject.SetActive(false);
            }

            if (!showing || Camera.main == null) return;

            Vector3 toCam = cardCanvas.transform.position - Camera.main.transform.position;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 0.01f)
            {
                cardCanvas.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
            }

            cardCanvas.transform.position = transform.position + Vector3.up * (Mathf.Sin(Time.time * 1.6f) * 0.05f);

            if (Time.time >= hideAtTime)
            {
                showing = false;
                Tween.Alpha(cardGroup, 0f, 0.6f);
            }
        }

        private Memory FindMemory(string waypointTitle)
        {
            for (int i = 0; i < memories.Length; i++)
            {
                if (string.Equals(memories[i].title, waypointTitle, System.StringComparison.OrdinalIgnoreCase))
                {
                    return memories[i];
                }
            }
            return new Memory { title = waypointTitle, story = "A quiet corner of Asraha — its story is still being written." };
        }

        private void BuildCard()
        {
            GameObject root = new GameObject("MemoryCard");
            root.transform.SetParent(transform, false);
            cardCanvas = root.AddComponent<Canvas>();
            cardCanvas.renderMode = RenderMode.WorldSpace;
            cardGroup = root.AddComponent<CanvasGroup>();
            cardRect = root.GetComponent<RectTransform>();
            cardRect.sizeDelta = new Vector2(560f, 300f);
            cardRect.localScale = Vector3.one * 0.00075f;

            Image panel = CreatePanel(root.transform, "Panel", new Color(0.10f, 0.08f, 0.06f, 0.92f));

            titleText = CreateText(root.transform, "Title", "LANDMARK", 44f, new Vector2(0f, 118f), new Vector2(520f, 56f));
            titleText.color = new Color(1f, 0.85f, 0.34f);
            titleText.fontStyle = FontStyles.Bold;

            storyText = CreateText(root.transform, "Story", "...", 30f, new Vector2(0f, -8f), new Vector2(520f, 180f));
            storyText.color = new Color(0.96f, 0.93f, 0.86f);

            // Panel renders behind the texts.
            panel.transform.SetAsFirstSibling();
        }

        private Image CreatePanel(Transform parent, string name, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.sprite = CreateRoundedSprite();
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            RectTransform rect = img.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(10f, 10f);
            rect.offsetMax = new Vector2(-10f, -10f);
            return img;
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
            RectTransform rect = tmp.rectTransform;
            rect.anchoredPosition = pos;
            rect.sizeDelta = sizeDelta;
            return tmp;
        }

        private static Sprite CreateRoundedSprite()
        {
            const int size = 96;
            const int corner = 18;
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color clear = new Color(1f, 1f, 1f, 0f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Min(x, size - 1 - x);
                    float dy = Mathf.Min(y, size - 1 - y);
                    bool inCornerZone = dx < corner && dy < corner;
                    bool inside = true;
                    if (inCornerZone)
                    {
                        float cx = corner - dx;
                        float cy = corner - dy;
                        inside = cx * cx + cy * cy <= corner * corner;
                    }
                    tex.SetPixel(x, y, inside ? Color.white : clear);
                }
            }
            tex.Apply(false, true);
            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(corner, corner, corner, corner));
            sprite.name = "MemoryCardPanel";
            return sprite;
        }
    }
}
