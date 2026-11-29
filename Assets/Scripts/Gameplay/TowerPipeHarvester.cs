using System;
using System.Collections.Generic;
using CuriesCrucible.Alchemy;
using CuriesCrucible.UI;
using UnityEngine;
using Color = UnityEngine.Color;

namespace CuriesCrucible.Gameplay
{
    /// <summary>
    /// Sistem interaktif "Tower Pipe Harvest Bubbles" (seperti gelembung panen di Clash of Clans).
    /// Mengelola 4 titik pipa distilasi di menara laboratorium:
    ///   1. Kiri Atas  : Bahan Basa (Biru)
    ///   2. Kiri Bawah : Bahan Pendingin (Cyan)
    ///   3. Kanan Atas : Bahan Asam (Merah)
    ///   4. Kanan Bawah: Bahan Katalis (Kuning)
    ///
    /// Menampilkan speech bubble floating (sorting order 600) ber-ekor penunjuk,
    /// animasi bobbing + pulse, collider interaktif, dan proteksi pelemparan ramuan
    /// ke jalanan melalui TowerPipeHarvester.IsPointerOverBubble().
    /// </summary>
    [DisallowMultipleComponent]
    public class TowerPipeHarvester : MonoBehaviour
    {
        public static TowerPipeHarvester Instance { get; private set; }

        /// <summary>Event terpanggil saat pemain berhasil memanen salah satu gelembung pipa.</summary>
        public static event Action<IngredientType> OnIngredientHarvested;

        [System.Serializable]
        public class HarvestPipe
        {
            [Tooltip("Nama label pipa untuk identifikasi di Inspector")]
            public string pipeName = "Pipe";

            [Tooltip("Transform titik pipa di menara (anchor)")]
            public Transform pipeAnchor;

            [Tooltip("Jenis bahan dasar yang disuling oleh pipa ini")]
            public IngredientType ingredientType = IngredientType.BahanBasa_Biru;

            [Header("Bubble References")]
            [Tooltip("Root GameObject gelembung notifikasi")]
            public GameObject bubbleRoot;

            [Tooltip("Transform gelembung untuk animasi bobbing/pulse")]
            public Transform bubbleTransform;

            [Tooltip("SpriteRenderer background gelembung (speech bubble dengan tail)")]
            public SpriteRenderer backgroundRenderer;

            [Tooltip("SpriteRenderer ikon bahan kimia di tengah gelembung")]
            public SpriteRenderer iconRenderer;

            [Tooltip("Collider2D untuk deteksi klik kursor")]
            public Collider2D bubbleCollider;

            [Header("Runtime State")]
            [Tooltip("Progress waktu penyulingan (detik)")]
            public float currentTimer = 0f;

            [Tooltip("Status apakah gelembung sedang aktif menunggu dipanen")]
            public bool isBubbleActive = false;

            [HideInInspector]
            public Vector3 initialLocalPos = Vector3.up * 0.65f;

            [HideInInspector]
            public float animPhaseOffset = 0f;

            [HideInInspector]
            public float spawnElapsed = 1f;

            [HideInInspector]
            public float hoverAmount = 0f;
        }

        [Header("Referensi")]
        public AlchemyManager alchemy;
        public Camera arenaCamera;

        [Header("Pengaturan Produksi")]
        [Tooltip("Jika false, timer produksi gelembung dihentikan (mis. selama tutorial awal).")]
        public bool productionEnabled = true;

        [Tooltip("Interval waktu penyulingan bahan per pipa (detik)")]
        public float productionInterval = 7.0f;

        [Tooltip("Batas maksimal stok per bahan dasar di AlchemyManager")]
        public int maxStockPerIngredient = 6;

        [Header("Animasi Gelembung")]
        [Tooltip("Kecepatan melayang naik-turun (bobbing)")]
        public float bobbingSpeed = 3.2f;

        [Tooltip("Jarak melayang naik-turun")]
        public float bobbingAmplitude = 0.08f;

        [Tooltip("Kecepatan denyut skala (pulsing)")]
        public float pulseSpeed = 4.0f;

        [Tooltip("Amplitudo denyut skala")]
        public float pulseAmplitude = 0.06f;

        [Tooltip("Sorting Order gelembung agar di atas balkon (500) dan Marie (450)")]
        public int bubbleSortingOrder = 600;

        [Header("Daftar Titik Pipa (4 Pipa Laboratorium)")]
        public List<HarvestPipe> pipes = new List<HarvestPipe>();

        [Header("Visual Feedback (+1 Popup)")]
        [Tooltip("Durasi teks popup +1 melayang dan memudar (detik)")]
        public float popupDuration = 0.85f;

        [Tooltip("Kecepatan teks popup meluncur ke atas")]
        public float popupRiseSpeed = 1.6f;

        // Internal tracking untuk feedback popup (+1)
        class FloatingPopup
        {
            public GameObject root;
            public TextMesh textMesh;
            public Vector3 startPos;
            public float age;
            public float duration;
            public Color baseColor;
        }

        // Internal tracking untuk ikon panen yang meluncur ke HUD
        class FlyingHarvestIcon
        {
            public GameObject root;
            public SpriteRenderer sr;
            public Vector3 p0;
            public Vector3 p1;
            public Vector3 p2;
            public Vector3 initialScale;
            public float duration;
            public float elapsed;
        }

        // Internal tracking untuk percikan partikel burst saat panen
        class HarvestSpark
        {
            public GameObject root;
            public SpriteRenderer sr;
            public Vector3 position;
            public Vector3 velocity;
            public Vector3 initialScale;
            public Color baseColor;
            public float duration;
            public float elapsed;
        }

        readonly List<FloatingPopup> _activePopups = new List<FloatingPopup>();
        readonly List<FlyingHarvestIcon> _activeFlyingIcons = new List<FlyingHarvestIcon>();
        readonly List<HarvestSpark> _activeSparks = new List<HarvestSpark>();
        Transform _popupContainer;
        static Sprite s_SparkSprite;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            ResolveReferences();
            InitializePipes();
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            for (int i = 0; i < _activePopups.Count; i++)
            {
                if (_activePopups[i] != null && _activePopups[i].root != null)
                    Destroy(_activePopups[i].root);
            }
            _activePopups.Clear();

            for (int i = 0; i < _activeFlyingIcons.Count; i++)
            {
                if (_activeFlyingIcons[i] != null && _activeFlyingIcons[i].root != null)
                    Destroy(_activeFlyingIcons[i].root);
            }
            _activeFlyingIcons.Clear();

            for (int i = 0; i < _activeSparks.Count; i++)
            {
                if (_activeSparks[i] != null && _activeSparks[i].root != null)
                    Destroy(_activeSparks[i].root);
            }
            _activeSparks.Clear();
        }

        void Start()
        {
            ResolveReferences();
        }

        void Update()
        {
            // Animasi feedback visual (popups, ikon meluncur ke HUD, burst sparks)
            // selalu berjalan dengan Time.unscaledDeltaTime agar tidak macet saat dialog tutorial mem-pause game (timeScale == 0)
            UpdatePopups();
            UpdateFlyingIcons();
            UpdateSparks();

            if (Time.timeScale <= 0f)
                return;

            UpdateProduction();
            UpdateBubbleAnimations();
            HandleHarvestInput();
        }

        public void ResolveReferences()
        {
            if (alchemy == null)
                alchemy = AlchemyManager.Instance.Ensure(() => FindObjectOfType<AlchemyManager>());

            if (arenaCamera == null)
                arenaCamera = Camera.main;

            if (_popupContainer == null)
            {
                Transform existing = transform.Find("Harvest_Popups_Container");
                if (existing != null)
                {
                    _popupContainer = existing;
                }
                else
                {
                    GameObject go = new GameObject("Harvest_Popups_Container");
                    go.transform.SetParent(transform, false);
                    _popupContainer = go.transform;
                }
            }
        }

        void InitializePipes()
        {
            for (int i = 0; i < pipes.Count; i++)
            {
                HarvestPipe pipe = pipes[i];
                if (pipe == null)
                    continue;

                pipe.animPhaseOffset = i * 1.57f; // phase offset berbeda agar tidak bergerak sinkron kaku
                pipe.spawnElapsed = 1f;
                pipe.hoverAmount = 0f;

                if (pipe.bubbleTransform != null)
                {
                    pipe.initialLocalPos = pipe.bubbleTransform.localPosition;
                    pipe.bubbleTransform.localRotation = Quaternion.identity;
                }

                // Wajib: nonaktifkan backgroundRenderer dan pastikan sortingOrder
                if (pipe.backgroundRenderer != null)
                {
                    pipe.backgroundRenderer.enabled = false;
                    pipe.backgroundRenderer.sortingOrder = bubbleSortingOrder;
                }

                // Wajib: ikon selalu Color.white (jangan ditimpa warna bahan)
                if (pipe.iconRenderer != null)
                {
                    pipe.iconRenderer.color = Color.white;
                    pipe.iconRenderer.sortingOrder = bubbleSortingOrder + 1;
                }

                // Nonaktifkan gelembung di awal jika belum siap
                if (pipe.bubbleRoot != null)
                    pipe.bubbleRoot.SetActive(pipe.isBubbleActive);
            }
        }

        // ------------------------------------------------------------------
        // Produksi Otomatis
        // ------------------------------------------------------------------

        void UpdateProduction()
        {
            if (!productionEnabled)
                return;

            if (alchemy == null)
                return;

            for (int i = 0; i < pipes.Count; i++)
            {
                HarvestPipe pipe = pipes[i];
                if (pipe == null)
                    continue;

                // Jika gelembung sudah muncul, jangan menambah timer (tunggu dipanen)
                if (pipe.isBubbleActive)
                    continue;

                // Cek stok bahan di AlchemyManager: jika sudah mencapai batas maksimal (6), tahan produksi
                int currentStock = GetStock(pipe.ingredientType);
                if (currentStock >= maxStockPerIngredient)
                    continue;

                pipe.currentTimer += Time.deltaTime;

                if (pipe.currentTimer >= productionInterval)
                {
                    ActivateBubble(pipe);
                }
            }
        }

        int GetStock(IngredientType type)
        {
            if (alchemy == null || alchemy.ingredientStock == null)
                return 0;

            int idx = (int)type;
            if (idx >= 0 && idx < alchemy.ingredientStock.Length)
                return alchemy.ingredientStock[idx];

            return 0;
        }

        void ActivateBubble(HarvestPipe pipe)
        {
            pipe.isBubbleActive = true;
            pipe.currentTimer = 0f;
            pipe.spawnElapsed = 0f; // Reset timer pop-in 0.35 detik
            pipe.hoverAmount = 0f;

            if (pipe.backgroundRenderer != null)
                pipe.backgroundRenderer.enabled = false;

            if (pipe.iconRenderer != null)
                pipe.iconRenderer.color = Color.white;

            if (pipe.bubbleRoot != null)
            {
                pipe.bubbleRoot.SetActive(true);

                if (pipe.bubbleTransform != null)
                {
                    pipe.bubbleTransform.localScale = Vector3.zero;
                    pipe.bubbleTransform.localRotation = Quaternion.identity;
                }
            }
        }

        // ------------------------------------------------------------------
        // Animasi Bubble (Spawn Pop-In, Hover Zoom & Tilt, Bobbing & Pulse)
        // ------------------------------------------------------------------

        void UpdateBubbleAnimations()
        {
            float time = Time.time;
            Vector2 mouseWorld = GetMouseWorldPosition();

            for (int i = 0; i < pipes.Count; i++)
            {
                HarvestPipe pipe = pipes[i];
                if (pipe == null || !pipe.isBubbleActive || pipe.bubbleTransform == null)
                    continue;

                // 1. Elastic Spawn Pop-In (0.35 detik): 0 -> 1.18 -> 1.0
                pipe.spawnElapsed += Time.deltaTime;
                float popScale = 1.0f;
                if (pipe.spawnElapsed < 0.35f)
                {
                    float t = Mathf.Clamp01(pipe.spawnElapsed / 0.35f);
                    if (t < 0.65f)
                    {
                        float u = t / 0.65f;
                        popScale = Mathf.Sin(u * (Mathf.PI * 0.5f)) * 1.18f;
                    }
                    else
                    {
                        float u = (t - 0.65f) / 0.35f;
                        float smooth = u * u * (3f - 2f * u);
                        popScale = Mathf.Lerp(1.18f, 1.0f, smooth);
                    }
                }

                // 2. Hover Tilt & Zoom saat kursor berada di atas bubble aktif
                bool isHovered = IsPointInsidePipeBubble(pipe, mouseWorld);
                float targetHover = isHovered ? 1f : 0f;
                pipe.hoverAmount = Mathf.MoveTowards(pipe.hoverAmount, targetHover, Time.deltaTime * 8.0f);

                float hoverScale = Mathf.Lerp(1.0f, 1.12f, pipe.hoverAmount);

                // Kemiringan rotasi Z yang lebih ekspresif saat hover
                float expressiveTilt = Mathf.Sin((time * 6.0f) + pipe.animPhaseOffset) * 12.0f * pipe.hoverAmount;
                pipe.bubbleTransform.localRotation = Quaternion.Euler(0f, 0f, expressiveTilt);

                // 3. Bobbing vertikal halus
                float bobOffset = Mathf.Sin((time + pipe.animPhaseOffset) * bobbingSpeed) * bobbingAmplitude;
                pipe.bubbleTransform.localPosition = pipe.initialLocalPos + new Vector3(0f, bobOffset, 0f);

                // 4. Denyut skala halus (pulsing)
                float pulse = 1f + Mathf.Sin((time + pipe.animPhaseOffset) * pulseSpeed) * pulseAmplitude;

                // Gabungan skala akhir
                pipe.bubbleTransform.localScale = Vector3.one * (popScale * pulse * hoverScale);
            }
        }

        // ------------------------------------------------------------------
        // Deteksi Kursor & Interaksi Klik
        // ------------------------------------------------------------------

        /// <summary>
        /// Mengecek apakah kursor mouse saat ini sedang mengarah ke salah satu gelembung panen aktif.
        /// Dipanggil oleh ArenaThrowTargeting untuk mencegah lemparan ramuan saat memanen.
        /// </summary>
        public static bool IsPointerOverBubble()
        {
            if (Instance == null)
                return false;

            return Instance.CheckPointerOverAnyBubble();
        }

        public bool CheckPointerOverAnyBubble()
        {
            Vector2 mouseWorld = GetMouseWorldPosition();

            for (int i = 0; i < pipes.Count; i++)
            {
                HarvestPipe pipe = pipes[i];
                if (pipe == null || !pipe.isBubbleActive)
                    continue;

                if (IsPointInsidePipeBubble(pipe, mouseWorld))
                    return true;
            }

            return false;
        }

        bool IsPointInsidePipeBubble(HarvestPipe pipe, Vector2 worldPos)
        {
            if (pipe.bubbleCollider != null && pipe.bubbleCollider.enabled && pipe.bubbleRoot != null && pipe.bubbleRoot.activeInHierarchy)
            {
                return pipe.bubbleCollider.OverlapPoint(worldPos);
            }

            // Fallback jarak radius jika collider belum terpasang
            if (pipe.bubbleTransform != null && pipe.bubbleRoot != null && pipe.bubbleRoot.activeInHierarchy)
            {
                float dist = Vector2.Distance(worldPos, pipe.bubbleTransform.position);
                return dist <= 0.55f;
            }

            return false;
        }

        Vector2 GetMouseWorldPosition()
        {
            Camera cam = arenaCamera != null ? arenaCamera : Camera.main;
            if (cam == null)
                return Vector2.zero;

            Vector3 screenPos = Input.mousePosition;
            screenPos.z = Mathf.Abs(cam.transform.position.z);
            Vector3 world = cam.ScreenToWorldPoint(screenPos);
            return new Vector2(world.x, world.y);
        }

        void HandleHarvestInput()
        {
            if (!Input.GetMouseButtonDown(0))
                return;

            Vector2 mouseWorld = GetMouseWorldPosition();

            for (int i = 0; i < pipes.Count; i++)
            {
                HarvestPipe pipe = pipes[i];
                if (pipe == null || !pipe.isBubbleActive)
                    continue;

                if (IsPointInsidePipeBubble(pipe, mouseWorld))
                {
                    Harvest(pipe);
                    break;
                }
            }
        }

        public void Harvest(HarvestPipe pipe)
        {
            if (pipe == null || !pipe.isBubbleActive)
                return;

            // Tambahkan stok bahan ke AlchemyManager
            if (alchemy != null)
            {
                bool success = alchemy.HarvestIngredient(pipe.ingredientType, 1);
                if (!success)
                {
                    // Stok sudah penuh (mencapai batas 6)
                    SpawnFloatingFeedback(pipe, "Stok Penuh!", Color.yellow);
                    return;
                }
            }

            // Animasi Harvest: Fly-to-HUD & Burst Sparks sebelum bubble disembunyikan
            SpawnHarvestFlyToHUD(pipe);
            SpawnBurstSparks(pipe);

            // Sembunyikan gelembung & reset timer
            pipe.isBubbleActive = false;
            pipe.currentTimer = 0f;
            pipe.hoverAmount = 0f;

            if (pipe.bubbleTransform != null)
                pipe.bubbleTransform.localRotation = Quaternion.identity;

            if (pipe.bubbleRoot != null)
                pipe.bubbleRoot.SetActive(false);

            // Munculkan feedback visual +1
            string shortName = GetShortIngredientName(pipe.ingredientType);
            Color textCol = AlchemyDatabase.IngredientColor(pipe.ingredientType);

            SpawnFloatingFeedback(pipe, "+1 " + shortName, textCol);

            // Picu event panen untuk tutorial & listener lainnya
            if (OnIngredientHarvested != null)
                OnIngredientHarvested(pipe.ingredientType);
        }

        // ------------------------------------------------------------------
        // Harvest FX: Fly-to-HUD & Burst Sparks
        // ------------------------------------------------------------------

        void SpawnHarvestFlyToHUD(HarvestPipe pipe)
        {
            if (pipe.iconRenderer == null || pipe.iconRenderer.sprite == null)
                return;

            Vector3 spawnPos = pipe.bubbleTransform != null
                ? pipe.bubbleTransform.position
                : (pipe.pipeAnchor != null ? pipe.pipeAnchor.position : transform.position);

            GameObject flyGo = new GameObject("Harvest_FlyIcon_" + pipe.ingredientType);
            flyGo.transform.SetParent(_popupContainer, false);
            flyGo.transform.position = spawnPos;

            // Skala awal ikon terbang 0.85f agar terbaca jelas
            Vector3 initScale = Vector3.one * 0.85f;
            flyGo.transform.localScale = initScale;

            SpriteRenderer sr = flyGo.AddComponent<SpriteRenderer>();
            sr.sprite = pipe.iconRenderer.sprite;
            sr.color = Color.white;
            sr.sortingOrder = bubbleSortingOrder + 100;

            // Tentukan posisi target area HUD kiri-bawah layar
            Camera cam = arenaCamera != null ? arenaCamera : Camera.main;
            Vector3 hudWorldPos;
            if (cam != null)
            {
                float camDist = Mathf.Abs(cam.transform.position.z);
                if (camDist < 0.1f) camDist = 10f;
                Vector3 vp = new Vector3(0.08f, 0.08f, camDist);
                hudWorldPos = cam.ViewportToWorldPoint(vp);
                hudWorldPos.z = 0f;
            }
            else
            {
                hudWorldPos = new Vector3(-6.5f, -3.5f, 0f);
            }

            // Titik kontrol kurva melengkung (Quadratic Bezier)
            Vector3 mid = (spawnPos + hudWorldPos) * 0.5f;
            Vector3 arcOffset = Vector3.up * 1.8f;
            if (spawnPos.x > hudWorldPos.x)
                arcOffset += Vector3.right * 0.8f;
            else
                arcOffset += Vector3.left * 0.8f;

            Vector3 controlPoint = mid + arcOffset;

            _activeFlyingIcons.Add(new FlyingHarvestIcon
            {
                root = flyGo,
                sr = sr,
                p0 = spawnPos,
                p1 = controlPoint,
                p2 = hudWorldPos,
                initialScale = initScale,
                duration = 0.75f, // Durasi 0.75 detik agar terlihat jelas meluncur melengkung
                elapsed = 0f
            });
        }

        void UpdateFlyingIcons()
        {
            for (int i = _activeFlyingIcons.Count - 1; i >= 0; i--)
            {
                FlyingHarvestIcon icon = _activeFlyingIcons[i];
                if (icon.root == null)
                {
                    _activeFlyingIcons.RemoveAt(i);
                    continue;
                }

                icon.elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(icon.elapsed / icon.duration);

                // Quadratic Bezier interpolation
                float u = 1f - t;
                Vector3 currentPos = (u * u * icon.p0) + (2f * u * t * icon.p1) + (t * t * icon.p2);
                icon.root.transform.position = currentPos;

                // Mengecil dari 0.85f ke 0.35f
                float currentScale = Mathf.Lerp(0.85f, 0.35f, t);
                icon.root.transform.localScale = Vector3.one * currentScale;

                // Memudar hanya di 30% akhir perjalanan (t > 0.7f)
                if (icon.sr != null)
                {
                    float alpha = 1.0f;
                    if (t > 0.7f)
                    {
                        float fadeProgress = (t - 0.7f) / 0.3f;
                        alpha = Mathf.Clamp01(1f - fadeProgress);
                    }
                    icon.sr.color = new Color(1f, 1f, 1f, alpha);
                }

                if (t >= 1f)
                {
                    Destroy(icon.root);
                    _activeFlyingIcons.RemoveAt(i);
                }
            }
        }

        static Sprite GetOrCreateSparkSprite()
        {
            if (s_SparkSprite != null && s_SparkSprite.texture != null)
                return s_SparkSprite;

            int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            Vector2 center = new Vector2(15.5f, 15.5f);
            float maxRadius = 15.0f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center);
                    if (dist >= maxRadius)
                    {
                        pixels[y * size + x] = new Color(1f, 1f, 1f, 0f);
                    }
                    else
                    {
                        float norm = dist / maxRadius;
                        // Kurva peluruhan yang lebih solid di tengah (Pow 1.25) agar bola cahaya tidak terlalu tipis
                        float alpha = Mathf.Pow(1f - norm, 1.25f);
                        pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply();

            // PPU 32f agar 1 unit lokal sprite = 1 world unit
            s_SparkSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 32f);
            return s_SparkSprite;
        }

        void SpawnBurstSparks(HarvestPipe pipe)
        {
            Vector3 spawnPos = pipe.bubbleTransform != null
                ? pipe.bubbleTransform.position
                : (pipe.pipeAnchor != null ? pipe.pipeAnchor.position : transform.position);

            Color tintColor = AlchemyDatabase.IngredientColor(pipe.ingredientType);
            Sprite sparkSprite = GetOrCreateSparkSprite();

            int sparkCount = 10; // 10 butir percikan

            for (int i = 0; i < sparkCount; i++)
            {
                GameObject sparkGo = new GameObject("Harvest_Spark_" + i);
                sparkGo.transform.SetParent(_popupContainer, false);
                sparkGo.transform.position = spawnPos;

                SpriteRenderer sr = sparkGo.AddComponent<SpriteRenderer>();
                sr.sprite = sparkSprite;
                sr.color = tintColor;
                sr.sortingOrder = bubbleSortingOrder + 105;

                // Ukuran awal partikel 0.22f hingga 0.36f world unit agar jelas terlihat di 1080p
                float particleSize = UnityEngine.Random.Range(0.22f, 0.36f);
                Vector3 initScale = Vector3.one * particleSize;
                sparkGo.transform.localScale = initScale;

                // Distribusi sudut melingkar dengan variasi acak per butir
                float angleDeg = (i * (360f / sparkCount)) + UnityEngine.Random.Range(-12f, 12f);
                float angleRad = angleDeg * Mathf.Deg2Rad;
                float speed = UnityEngine.Random.Range(3.0f, 4.8f);

                // Arah menyebar melesat keluar dengan sedikit bias naik
                Vector3 dir = new Vector3(Mathf.Cos(angleRad), Mathf.Sin(angleRad) + 0.2f, 0f).normalized;
                Vector3 initialVelocity = dir * speed;

                _activeSparks.Add(new HarvestSpark
                {
                    root = sparkGo,
                    sr = sr,
                    position = spawnPos,
                    velocity = initialVelocity,
                    baseColor = tintColor,
                    initialScale = initScale,
                    duration = UnityEngine.Random.Range(0.55f, 0.75f), // Durasi 0.55 - 0.75 detik
                    elapsed = 0f
                });
            }
        }

        void UpdateSparks()
        {
            for (int i = _activeSparks.Count - 1; i >= 0; i--)
            {
                HarvestSpark spark = _activeSparks[i];
                if (spark.root == null)
                {
                    _activeSparks.RemoveAt(i);
                    continue;
                }

                float dt = Time.unscaledDeltaTime;
                spark.elapsed += dt;
                float t = Mathf.Clamp01(spark.elapsed / spark.duration);

                // Drag/damping eksponensial memakai Time.unscaledDeltaTime (melambat halus)
                spark.velocity *= Mathf.Exp(-3.8f * dt);

                // Gravitasi ringan
                spark.velocity += Vector3.down * 1.6f * dt;

                spark.position += spark.velocity * dt;
                spark.root.transform.position = spark.position;

                // Mengecil dan memudar (smooth fade-out)
                float fade = 1f - t;
                float smoothFade = fade * fade;

                spark.root.transform.localScale = spark.initialScale * fade;

                if (spark.sr != null)
                {
                    Color c = spark.baseColor;
                    c.a = Mathf.Clamp01(smoothFade);
                    spark.sr.color = c;
                }

                if (t >= 1f)
                {
                    Destroy(spark.root);
                    _activeSparks.RemoveAt(i);
                }
            }
        }

        /// <summary>Paksa munculkan gelembung panen untuk jenis bahan tertentu (berguna untuk tutorial / testing).</summary>
        public void ForceSpawnBubble(IngredientType type)
        {
            for (int i = 0; i < pipes.Count; i++)
            {
                if (pipes[i] != null && pipes[i].ingredientType == type)
                {
                    ActivateBubble(pipes[i]);
                }
            }
        }

        /// <summary>Paksa munculkan keempat gelembung panen sekaligus (dipakai tahap akhir tutorial).</summary>
        public void ForceSpawnAllBubbles()
        {
            for (int i = 0; i < pipes.Count; i++)
            {
                if (pipes[i] != null)
                    ActivateBubble(pipes[i]);
            }
        }

        /// <summary>Jumlah gelembung panen yang masih aktif menunggu dipanen.</summary>
        public int ActiveBubbleCount()
        {
            int count = 0;
            for (int i = 0; i < pipes.Count; i++)
            {
                if (pipes[i] != null && pipes[i].isBubbleActive)
                    count++;
            }
            return count;
        }

        string GetShortIngredientName(IngredientType type)
        {
            switch (type)
            {
                case IngredientType.BahanBasa_Biru: return "Basa";
                case IngredientType.BahanPendingin_Cyan: return "Pendingin";
                case IngredientType.BahanAsam_Merah: return "Asam";
                case IngredientType.BahanKatalis_Kuning: return "Katalis";
                default: return "Bahan";
            }
        }

        // ------------------------------------------------------------------
        // Visual Feedback (+1 Popup)
        // ------------------------------------------------------------------

        void SpawnFloatingFeedback(HarvestPipe pipe, string text, Color color)
        {
            Vector3 spawnPos = pipe.bubbleTransform != null 
                ? pipe.bubbleTransform.position 
                : (pipe.pipeAnchor != null ? pipe.pipeAnchor.position + Vector3.up * 0.7f : transform.position);

            GameObject go = new GameObject("Harvest_Popup_" + text);
            go.transform.SetParent(_popupContainer, false);
            go.transform.position = spawnPos;

            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = 28;
            tm.characterSize = 0.08f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;

            Font safeFont = ZombieIntroSpotlight.GetSafeFont();
            if (safeFont != null)
            {
                tm.font = safeFont;
                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.material = safeFont.material;
                    mr.sortingOrder = bubbleSortingOrder + 50; // di atas gelembung
                }
            }

            _activePopups.Add(new FloatingPopup
            {
                root = go,
                textMesh = tm,
                startPos = spawnPos,
                age = 0f,
                duration = Mathf.Max(0.2f, popupDuration),
                baseColor = color
            });
        }

        void UpdatePopups()
        {
            for (int i = _activePopups.Count - 1; i >= 0; i--)
            {
                FloatingPopup pop = _activePopups[i];
                if (pop.root == null)
                {
                    _activePopups.RemoveAt(i);
                    continue;
                }

                pop.age += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(pop.age / pop.duration);

                // Bergerak meluncur ke atas
                pop.root.transform.position = pop.startPos + new Vector3(0f, t * popupRiseSpeed, 0f);

                // Fade-out alpha
                if (pop.textMesh != null)
                {
                    Color c = pop.baseColor;
                    c.a = Mathf.Lerp(1f, 0f, t * t);
                    pop.textMesh.color = c;
                }

                if (t >= 1f)
                {
                    Destroy(pop.root);
                    _activePopups.RemoveAt(i);
                }
            }
        }

        // ------------------------------------------------------------------
        // Scene View Gizmos (Mempermudah developer menggeser titik pipa)
        // ------------------------------------------------------------------

        void OnDrawGizmos()
        {
            if (pipes == null)
                return;

            for (int i = 0; i < pipes.Count; i++)
            {
                HarvestPipe pipe = pipes[i];
                if (pipe == null || pipe.pipeAnchor == null)
                    continue;

                Color col = AlchemyDatabase.IngredientColor(pipe.ingredientType);
                Gizmos.color = col;

                Vector3 anchorPos = pipe.pipeAnchor.position;

                // Titik Pipa
                Gizmos.DrawWireSphere(anchorPos, 0.22f);

                // Titik Gelembung
                Vector3 bubblePos = pipe.bubbleTransform != null 
                    ? pipe.bubbleTransform.position 
                    : anchorPos + Vector3.up * 0.65f;

                Gizmos.DrawLine(anchorPos, bubblePos);
                Gizmos.DrawWireSphere(bubblePos, 0.40f);

#if UNITY_EDITOR
                UnityEditor.Handles.Label(
                    anchorPos + Vector3.down * 0.25f,
                    pipe.pipeName + " (" + GetShortIngredientName(pipe.ingredientType) + ")"
                );
#endif
            }
        }
    }
}
