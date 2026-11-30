using System;
using System.Collections.Generic;
using CuriesCrucible.Arena25D;
using CuriesCrucible.UI;
using UnityEngine;
using UnityEngine.UI;

namespace CuriesCrucible.Gameplay
{
    /// <summary>
    /// Sistem "New Zombie Spotlight & Quick Info":
    /// Mendeteksi kemunculan pertama kali dari setiap jenis zombie dalam satu sesi permainan,
    /// menunggu ~0.6 detik hingga zombie terlihat jelas di jalan, lalu melakukan zoom & pan sinematik
    /// dengan kamera Main Camera (Time.timeScale = 0f, zoom ~55% ukuran normal), memblokir lemparan ramuan
    /// dan peracikan di AlchemyManager, serta menampilkan kartu Quick Info yang sudah dibuat manual di
    /// Scene Editor (referensi UI dihubungkan lewat Inspector).
    /// Tekan [SPASI] atau klik tombol LANJUT [SPACE] untuk mengembalikan kamera secara halus dan melanjutkan game.
    /// Kompatibel 100% WebGL dan Unity 2022.3.62f3.
    ///
    /// Catatan: Seluruh pembuatan UI prosedural dan penimpaan gaya visual (warna, sprite, ukuran font,
    /// ukuran/posisi RectTransform) telah dihapus. Desain kartu sepenuhnya berasal dari Scene Editor;
    /// skrip ini hanya mengisi teks, mengaktifkan/menonaktifkan kartu, dan mengatur waktu.
    /// </summary>
    [DisallowMultipleComponent]
    public class ZombieIntroSpotlight : MonoBehaviour
    {
        public static ZombieIntroSpotlight Instance { get; private set; }

        /// <summary>Apakah spotlight kamera & kartu info sedang aktif.</summary>
        public static bool IsSpotlightActive { get; private set; }

        /// <summary>Ditahan saat PrologueTutorialManager sedang aktif agar tidak bentrok.</summary>
        public static bool IsPausedByTutorial { get; set; } = false;

        [Header("Referensi Kamera")]
        public Camera mainCamera;
        public Arena25DCameraRig cameraRig;

        [Header("Pengaturan Pan & Zoom")]
        [Tooltip("Faktor skala zoom terhadap ukuran awal kamera (0.88 = zoom ringan 88% dari orthographicSize awal).")]
        [Range(0.75f, 0.95f)]
        public float zoomMultiplier = 0.88f;

        [Tooltip("Kecepatan lerp kamera (unscaled time). Dipertahankan untuk kompatibilitas Inspector.")]
        public float panSpeed = 6.0f;

        [Tooltip("Durasi transisi pan & zoom kamera SmoothStep (detik, disarankan 1.0f - 1.4f).")]
        [Range(0.4f, 2.5f)]
        public float panDuration = 1.15f;

        [Tooltip("Jeda waktu (detik) setelah spawn sebelum kamera mulai bergerak, agar zombie masuk terlihat jelas di jalan.")]
        public float spawnDelay = 0.6f;

        [Header("Batas Gerak Kamera (Opsional)")]
        [Tooltip("SpriteRenderer BG_Arena untuk batas clamp kamera. Kosongkan untuk deteksi otomatis.")]
        public SpriteRenderer arenaBackground;

        [Header("UI Kartu Quick Info (Referensi Scene Editor)")]
        [Tooltip("Canvas overlay kartu info. Hubungkan manual ke kartu buatan sendiri di Scene Editor.")]
        public GameObject cardCanvasRoot;
        public TMPro.TextMeshProUGUI zombieTitleText;
        public TMPro.TextMeshProUGUI weaknessBodyText;
        public TMPro.TextMeshProUGUI tabooBodyText;
        public Button continueButton;

        [Header("Kartu — Data per Jenis Zombie")]
        [Tooltip("Urutan: 0=Asam, 1=Basa, 2=Api, 3=Besi, 4=Boss. Teks kosong = memakai data bawaan.")]
        public ZombieIntroCardData[] cardData = new ZombieIntroCardData[5];

        enum SpotlightState
        {
            Idle,
            WaitingDelay,
            PanningIn,
            ShowingCard,
            PanningOut
        }

        static readonly HashSet<ZombieType> _introducedTypes = new HashSet<ZombieType>();
        readonly Queue<ZombieChemicalEntity> _pendingQueue = new Queue<ZombieChemicalEntity>();

        SpotlightState _state = SpotlightState.Idle;
        ZombieChemicalEntity _targetZombie;
        float _delayTimer;

        Vector3 _originalCamPos;
        float _originalCamSize;
        Vector3 _panStartPos;
        float _panStartSize;
        Vector3 _targetCamPos;
        float _targetCamSize;
        float _panElapsed;

        Bounds _arenaBounds;
        bool _hasArenaBounds;
        int _lastSpotlightScreenW;
        int _lastSpotlightScreenH;
        bool _isQuitting;
        bool _isDisabling;
        bool _isFinishing;

        bool _hudHiddenBySpotlight;
        bool _prevBottomActive;
        bool _prevTopActive;
        bool _prevHotbarActive;
        bool _prevCraftActive;

        static Font _cachedFont;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoIntegrateOnSceneLoad()
        {
            if (Instance == null)
            {
                ZombieIntroSpotlight existing = FindObjectOfType<ZombieIntroSpotlight>();
                if (existing == null)
                {
                    GameObject managerGo = GameObject.Find("Game_Manager");
                    if (managerGo != null)
                    {
                        existing = managerGo.AddComponent<ZombieIntroSpotlight>();
                    }
                    else
                    {
                        GameObject newGo = new GameObject("Zombie_Intro_Spotlight");
                        existing = newGo.AddComponent<ZombieIntroSpotlight>();
                    }
                }
                existing.ResolveCamera();
                existing.ResolveArenaBounds();
            }
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // Reset daftar zombie yang diperkenalkan pada awal sesi baru / restart scene
            ResetIntroduced();

            ResolveCamera();
            ResolveArenaBounds();

            // Tombol Lanjut: sambungkan aksi lanjut (aman bila onClick juga diisi manual di Inspector,
            // karena OnContinueClicked hanya bereaksi saat kartu sedang tampil).
            if (continueButton != null)
                continueButton.onClick.AddListener(OnContinueClicked);
        }

        void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        void OnEnable()
        {
            WaveManager.OnZombieSpawned += HandleZombieSpawned;
        }

        void OnDisable()
        {
            WaveManager.OnZombieSpawned -= HandleZombieSpawned;

            if (_isDisabling)
                return;

            _isDisabling = true;
            try
            {
                if (_isQuitting || !gameObject.scene.isLoaded)
                {
                    // Saat scene unload / keluar Play Mode, reset state tanpa mengaktifkan komponen lain.
                    IsSpotlightActive = false;
                    _targetZombie = null;
                    _state = SpotlightState.Idle;
                    _hudHiddenBySpotlight = false;
                    Time.timeScale = 1f;
                    return;
                }

                if (IsSpotlightActive)
                {
                    EndSpotlightInstant();
                }
                RestoreGameplayHUD();
            }
            finally
            {
                _isDisabling = false;
            }
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>Reset riwayat tipe zombie yang sudah diperkenalkan (misal untuk restart scene).</summary>
        public static void ResetIntroduced()
        {
            _introducedTypes.Clear();
        }

        public void ResolveCamera()
        {
            if (mainCamera == null)
                mainCamera = Camera.main;

            if (mainCamera != null && cameraRig == null)
                cameraRig = mainCamera.GetComponent<Arena25DCameraRig>();
        }

        public void ResolveArenaBounds()
        {
            if (arenaBackground == null)
            {
                GameObject bgGo = GameObject.Find("BG_Arena");
                if (bgGo == null)
                    bgGo = GameObject.Find("Arena_25D");
                if (bgGo == null)
                    bgGo = GameObject.Find("Background");
                if (bgGo != null)
                {
                    arenaBackground = bgGo.GetComponent<SpriteRenderer>();
                    if (arenaBackground == null)
                        arenaBackground = bgGo.GetComponentInChildren<SpriteRenderer>();
                }
            }

            if (arenaBackground != null)
            {
                _arenaBounds = arenaBackground.bounds;
                _hasArenaBounds = true;
            }
            else
            {
                // Fallback batas arena default
                _arenaBounds = new Bounds(Vector3.zero, new Vector3(17.2f, 9.6f, 10f));
                _hasArenaBounds = true;
            }
        }

        void HandleZombieSpawned(ZombieChemicalEntity zombie)
        {
            if (zombie == null)
                return;

            // Tahan bila tutorial prolog sedang berjalan
            if (IsPausedByTutorial || (PrologueTutorialManager.Instance != null && PrologueTutorialManager.Instance.CurrentState != PrologueState.Completed && PrologueTutorialManager.Instance.CurrentState != PrologueState.NotStarted))
                return;

            // Jika tipe zombie ini belum pernah diperkenalkan dalam sesi ini
            if (!_introducedTypes.Contains(zombie.zombieType))
            {
                _introducedTypes.Add(zombie.zombieType);
                _pendingQueue.Enqueue(zombie);
            }
        }

        void Update()
        {
            // Jangan memproses queue jika sedang ditahan oleh tutorial prolog
            if (IsPausedByTutorial || (PrologueTutorialManager.Instance != null && PrologueTutorialManager.Instance.CurrentState != PrologueState.Completed && PrologueTutorialManager.Instance.CurrentState != PrologueState.NotStarted))
                return;

            // Ambil kandidat dari antrean jika sedang Idle
            if (_state == SpotlightState.Idle && _pendingQueue.Count > 0)
            {
                ZombieChemicalEntity next = _pendingQueue.Dequeue();
                if (next != null && !next.IsDead)
                {
                    _targetZombie = next;
                    _delayTimer = spawnDelay;
                    _state = SpotlightState.WaitingDelay;
                }
            }

            switch (_state)
            {
                case SpotlightState.WaitingDelay:
                    UpdateWaitingDelay();
                    break;

                case SpotlightState.ShowingCard:
                    UpdateShowingCard();
                    break;
            }
        }

        void LateUpdate()
        {
            if (_state == SpotlightState.PanningIn)
            {
                UpdatePanningInLate();
            }
            else if (_state == SpotlightState.PanningOut)
            {
                UpdatePanningOutLate();
            }
        }

        void UpdateWaitingDelay()
        {
            if (_targetZombie == null || _targetZombie.IsDead)
            {
                _state = SpotlightState.Idle;
                return;
            }

            // Hitung mundur dengan deltaTime (simulasi game masih berjalan normal di sini)
            _delayTimer -= Time.deltaTime;
            if (_delayTimer <= 0f)
            {
                StartSpotlight();
            }
        }

        void StartSpotlight()
        {
            if (_targetZombie == null || _targetZombie.IsDead)
            {
                _state = SpotlightState.Idle;
                return;
            }

            ResolveCamera();
            if (mainCamera == null)
            {
                _state = SpotlightState.Idle;
                return;
            }

            IsSpotlightActive = true;

            // Simpan konfigurasi awal kamera
            _originalCamPos = mainCamera.transform.position;
            _originalCamSize = mainCamera.orthographicSize;
            _panStartPos = _originalCamPos;
            _panStartSize = _originalCamSize;
            _panElapsed = 0f;

            // Nonaktifkan sementara CameraRig agar tidak menimpa zoom kamera
            if (cameraRig != null)
                cameraRig.enabled = false;

            // Set zoomSize dinamis berdasarkan initialOrthoSize * zoomMultiplier (~85-90% ukuran normal),
            // selalu di-clamp ke batas BG_Arena agar tidak muncul bar biru di Fullscreen ultrawide.
            _targetCamSize = ClampCameraSize(_originalCamSize * Mathf.Clamp(zoomMultiplier, 0.75f, 0.95f));

            // Fokuskan kamera ke posisi zombie dengan clamp ketat batas background arena
            Vector3 zombiePos = _targetZombie.transform.position;
            _targetCamPos = ClampCameraPosition(new Vector3(zombiePos.x, zombiePos.y, -10f), _targetCamSize);

            _lastSpotlightScreenW = Screen.width;
            _lastSpotlightScreenH = Screen.height;

            // Sembunyikan sementara elemen HUD gameplay
            HideGameplayHUD();

            // Bekukan simulasi game & hentikan pergerakan / tembakan sementara
            Time.timeScale = 0f;

            _state = SpotlightState.PanningIn;
        }

        void UpdatePanningInLate()
        {
            if (mainCamera == null)
            {
                FinishSpotlight();
                return;
            }

            // Re-clamp target bila resolusi / aspect berubah selama transisi (mis. toggle Fullscreen).
            _targetCamSize = ClampCameraSize(_targetCamSize);
            if (_targetZombie != null)
            {
                Vector3 zPos = _targetZombie.transform.position;
                _targetCamPos = ClampCameraPosition(new Vector3(zPos.x, zPos.y, -10f), _targetCamSize);
            }

            float duration = Mathf.Max(0.2f, panDuration);
            _panElapsed += Time.unscaledDeltaTime;
            float normalizedTime = Mathf.Clamp01(_panElapsed / duration);
            float eased = Mathf.SmoothStep(0f, 1f, normalizedTime);

            float nextSize = ClampCameraSize(Mathf.Lerp(_panStartSize, _targetCamSize, eased));
            Vector3 nextPos = ClampCameraPosition(Vector3.Lerp(_panStartPos, _targetCamPos, eased), nextSize);

            mainCamera.orthographicSize = nextSize;
            mainCamera.transform.position = nextPos;

            if (normalizedTime >= 1f)
            {
                mainCamera.orthographicSize = ClampCameraSize(_targetCamSize);
                mainCamera.transform.position = ClampCameraPosition(_targetCamPos, mainCamera.orthographicSize);
                _lastSpotlightScreenW = Screen.width;
                _lastSpotlightScreenH = Screen.height;
                ShowCardUI();
                _state = SpotlightState.ShowingCard;
            }
        }

        void UpdateShowingCard()
        {
            // Jika browser resize / toggle Fullscreen saat kartu spotlight sedang tampil,
            // re-clamp orthographicSize dan posisi kamera agar tidak muncul bar biru di tepi arena.
            if (mainCamera != null && (Screen.width != _lastSpotlightScreenW || Screen.height != _lastSpotlightScreenH))
            {
                _lastSpotlightScreenW = Screen.width;
                _lastSpotlightScreenH = Screen.height;

                float desiredZoom = _originalCamSize * Mathf.Clamp(zoomMultiplier, 0.75f, 0.95f);
                _targetCamSize = ClampCameraSize(desiredZoom);
                mainCamera.orthographicSize = _targetCamSize;

                Vector3 focus = _targetZombie != null ? _targetZombie.transform.position : _targetCamPos;
                _targetCamPos = ClampCameraPosition(new Vector3(focus.x, focus.y, -10f), _targetCamSize);
                mainCamera.transform.position = _targetCamPos;
            }

            // Input [SPASI] atau [ENTER] untuk melanjutkan
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
            {
                OnContinueClicked();
            }
        }

        void UpdatePanningOutLate()
        {
            if (mainCamera == null)
            {
                FinishSpotlight();
                return;
            }

            float safeOriginalSize = ClampCameraSize(_originalCamSize);
            Vector3 safeOriginalPos = ClampCameraPosition(new Vector3(_originalCamPos.x, _originalCamPos.y, -10f), safeOriginalSize);

            float duration = Mathf.Max(0.2f, panDuration);
            _panElapsed += Time.unscaledDeltaTime;
            float normalizedTime = Mathf.Clamp01(_panElapsed / duration);
            float eased = Mathf.SmoothStep(0f, 1f, normalizedTime);

            float nextSize = ClampCameraSize(Mathf.Lerp(_panStartSize, safeOriginalSize, eased));
            Vector3 nextPos = ClampCameraPosition(Vector3.Lerp(_panStartPos, safeOriginalPos, eased), nextSize);

            mainCamera.orthographicSize = nextSize;
            mainCamera.transform.position = nextPos;

            if (normalizedTime >= 1f)
            {
                FinishSpotlight();
            }
        }

        public void OnContinueClicked()
        {
            if (_state != SpotlightState.ShowingCard)
                return;

            HideCardUI();
            if (mainCamera != null)
            {
                _panStartPos = mainCamera.transform.position;
                _panStartSize = mainCamera.orthographicSize;
            }
            else
            {
                _panStartPos = _targetCamPos;
                _panStartSize = _targetCamSize;
            }
            _panElapsed = 0f;
            _state = SpotlightState.PanningOut;
        }

        void FinishSpotlight()
        {
            if (_isFinishing)
                return;

            _isFinishing = true;
            try
            {
                // Reset status terlebih dahulu agar tidak terjadi re-entry saat cameraRig / HUD diaktifkan kembali.
                IsSpotlightActive = false;
                _targetZombie = null;
                _state = SpotlightState.Idle;
                Time.timeScale = 1f;

                if (mainCamera != null && mainCamera.gameObject.activeInHierarchy)
                {
                    float safeSize = ClampCameraSize(_originalCamSize);
                    mainCamera.orthographicSize = safeSize;
                    mainCamera.transform.position = ClampCameraPosition(new Vector3(_originalCamPos.x, _originalCamPos.y, -10f), safeSize);
                }

                if (!_isQuitting && cameraRig != null && cameraRig.gameObject.activeInHierarchy && gameObject.activeInHierarchy)
                    cameraRig.enabled = true;

                RestoreGameplayHUD();
            }
            finally
            {
                _isFinishing = false;
            }
        }

        void EndSpotlightInstant()
        {
            if (!IsSpotlightActive && _state == SpotlightState.Idle)
                return;

            HideCardUI();
            FinishSpotlight();
        }

        float ClampCameraSize(float desiredSize)
        {
            const float minSize = 1.5f;
            float size = Mathf.Max(minSize, desiredSize);

            if (!_hasArenaBounds || mainCamera == null)
                return size;

            if (arenaBackground != null && arenaBackground.gameObject.activeInHierarchy)
                _arenaBounds = arenaBackground.bounds;

            if (_arenaBounds.size.x <= 1f || _arenaBounds.size.y <= 1f)
                return size;

            float aspect = Mathf.Max(0.01f, mainCamera.aspect);
            float maxAllowed = Mathf.Min(_arenaBounds.extents.y, _arenaBounds.extents.x / aspect);
            return Mathf.Clamp(size, minSize, Mathf.Max(minSize, maxAllowed));
        }

        Vector3 ClampCameraPosition(Vector3 desired, float camSize)
        {
            desired.z = -10f;
            if (!_hasArenaBounds || mainCamera == null)
                return desired;

            if (arenaBackground != null && arenaBackground.gameObject.activeInHierarchy)
                _arenaBounds = arenaBackground.bounds;

            float aspect = Mathf.Max(0.01f, mainCamera.aspect);
            float halfH = camSize;
            float halfW = halfH * aspect;

            // Clamping ketat tanpa offset negatif sehingga kamera tidak pernah keluar batas arena
            float minX = _arenaBounds.min.x + halfW;
            float maxX = _arenaBounds.max.x - halfW;
            float minY = _arenaBounds.min.y + halfH;
            float maxY = _arenaBounds.max.y - halfH;

            float clampedX = (minX <= maxX) ? Mathf.Clamp(desired.x, minX, maxX) : _arenaBounds.center.x;
            float clampedY = (minY <= maxY) ? Mathf.Clamp(desired.y, minY, maxY) : _arenaBounds.center.y;

            return new Vector3(clampedX, clampedY, -10f);
        }

        void HideGameplayHUD()
        {
            if (_hudHiddenBySpotlight)
                return;

            var ui = GameplayUIBridge.Instance;
            if (ui == null)
                return;

            _hudHiddenBySpotlight = true;

            if (ui.bottomPanel != null)
            {
                _prevBottomActive = ui.bottomPanel.activeSelf;
                ui.bottomPanel.SetActive(false);
            }
            if (ui.topPanel != null)
            {
                _prevTopActive = ui.topPanel.activeSelf;
                ui.topPanel.SetActive(false);
            }
            if (ui.hotbarRoot != null)
            {
                _prevHotbarActive = ui.hotbarRoot.activeSelf;
                ui.hotbarRoot.SetActive(false);
            }
            if (ui.craftPanel != null)
            {
                _prevCraftActive = ui.craftPanel.activeSelf;
                ui.craftPanel.SetActive(false);
            }
        }

        void RestoreGameplayHUD()
        {
            if (!_hudHiddenBySpotlight)
                return;

            _hudHiddenBySpotlight = false;

            if (_isQuitting)
                return;

            var ui = GameplayUIBridge.Instance;
            if (ui == null || !ui.gameObject.activeInHierarchy)
                return;

            if (ui.bottomPanel != null)
                ui.bottomPanel.SetActive(_prevBottomActive);
            if (ui.topPanel != null)
                ui.topPanel.SetActive(_prevTopActive);
            if (ui.hotbarRoot != null)
                ui.hotbarRoot.SetActive(_prevHotbarActive);
            if (ui.craftPanel != null)
                ui.craftPanel.SetActive(_prevCraftActive);
        }

        // ==================================================================
        // UI Kartu Quick Info (dibuat manual di Scene Editor)
        // ==================================================================

        void ShowCardUI()
        {
            if (_targetZombie == null)
                return;

            ZombieType type = _targetZombie.zombieType;
            ZombieIntroCardData data = ResolveCardData(type);

            // Hanya mengisi teks murni dari data Inspector
            if (zombieTitleText != null)
                zombieTitleText.text = data != null ? data.title : string.Empty;

            if (weaknessBodyText != null)
                weaknessBodyText.text = data != null ? data.weaknessText : string.Empty;

            if (tabooBodyText != null)
                tabooBodyText.text = data != null ? data.mutationRiskText : string.Empty;

            if (cardCanvasRoot != null)
                cardCanvasRoot.SetActive(true);
        }

        void HideCardUI()
        {
            if (cardCanvasRoot != null)
                cardCanvasRoot.SetActive(false);
        }

        /// <summary>
        /// Helper font umum (dipakai lintas sistem: ChemicalFeedbackManager, TowerPipeHarvester,
        /// ZombieChemicalEntity). Bukan bagian dari styling/isi kartu.
        /// </summary>
        public static Font GetSafeFont()
        {
            if (_cachedFont != null)
                return _cachedFont;

            // Prioritas 1: Font kustom dari Assets/Resources/Fonts (mis. Cinzel)
            Font[] customFonts = Resources.LoadAll<Font>("Fonts");
            if (customFonts != null && customFonts.Length > 0)
            {
                for (int i = 0; i < customFonts.Length; i++)
                {
                    if (customFonts[i] != null)
                    {
                        _cachedFont = customFonts[i];
                        return _cachedFont;
                    }
                }
            }

            _cachedFont = Resources.Load<Font>("Fonts/Cinzel-VariableFont_wght");
            if (_cachedFont != null)
                return _cachedFont;

            // Prioritas 2: Builtin LegacyRuntime.ttf (standar Unity 2022.3+)
            _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Prioritas 2: Dynamic font dari OS (Arial 16pt)
            if (_cachedFont == null)
            {
                try
                {
                    _cachedFont = Font.CreateDynamicFontFromOSFont("Arial", 16);
                }
                catch {}
            }

            // Prioritas 3: Fallback ke font apa pun yang terdaftar di Resources
            if (_cachedFont == null)
            {
                Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
                if (fonts != null && fonts.Length > 0)
                {
                    for (int i = 0; i < fonts.Length; i++)
                    {
                        if (fonts[i] != null)
                        {
                            _cachedFont = fonts[i];
                            break;
                        }
                    }
                }
            }

            return _cachedFont;
        }

        /// <summary>
        /// Ambil data kartu murni dari array Card Data di Inspector (tanpa teks otomatis dari kode).
        /// </summary>
        ZombieIntroCardData ResolveCardData(ZombieType type)
        {
            int index = (int)type;
            if (cardData != null && index >= 0 && index < cardData.Length && cardData[index] != null)
                return cardData[index];

            return new ZombieIntroCardData();
        }
    }
}