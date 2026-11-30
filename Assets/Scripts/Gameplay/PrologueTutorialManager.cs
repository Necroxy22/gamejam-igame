using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using CuriesCrucible.Alchemy;
using CuriesCrucible.Arena25D;
using CuriesCrucible.Audio;
using CuriesCrucible.Player;
using CuriesCrucible.UI;

namespace CuriesCrucible.Gameplay
{
    public enum PrologueState
    {
        NotStarted,
        Intro1_FadeOutScreen,        // State 1: Screen_Fade_Overlay alpha 1 -> 0 menampilkan seluruh arena penuh
        Intro1b_HoldFullArena,       // State 1b: Tahan tampilan seluruh arena selama ~2 detik sebelum zoom ke menara
        Intro2_DelayAndWizardFadeIn, // State 2: Kamera zoom in ke balkon menara lalu Wizard fade in alpha 0 -> 1
        Intro3_WizardWalkLeft,       // State 3: Wizard jalan ke kiri sedikit & tetap menengok ke kiri
        Intro4_CameraZoomOutFirst,   // State 4: Kamera zoom out pertama ke overview arena
        Intro5_SpawnTutorialZombie,  // State 5: Spawn 1 zombie tutorial + jeda singkat
        Intro6_CameraZoomInZombie,   // State 6: Kamera zoom in menyorot zombie + hold
        Intro7_CameraZoomOutSecond,  // State 7: Kamera zoom out kedua ke framing penuh arena
        Intro8_WizardFocusAndSpeech, // State 8: Kamera tetap di overview arena penuh + tampilkan Marie_SpeechBubble
        Step1_ScoutZombie,           // State 9+: Lempar 1 ramuan untuk membunuh Tutorial_Scout_Zombie
        Step1_CameraPan,             // Petunjuk tombol A & D untuk pan kamera
        Step3_IntroHUD_BottomPanel,  // Sorot Bottom_panel (stok 4 bahan)
        Step3_IntroHUD_Hotbar,       // Sorot 6 slot Hotbar
        Step4_ClickCraftButton,      // Sorot tombol Crafting di tengah Hotbar
        Step5_Tour_Stock,            // 5a. Sorot panel bahan dasar (kiri)
        Step5_Tour_Cauldron,         // 5b. Sorot slot1 & slot2 kuali
        Step5_Tour_PHResult,         // 5c. Sorot indikator pH & Hasil
        Step5_Tour_RecipeDrawer,     // 5d. Buka laci resep otomatis & sorot kartu resep
        Step6_DragIngredients,       // 6a. Instruksikan drag 1x Basa + 1x Pendingin ke kuali
        Step6_ClickBrew,             // 6b. Begitu slot terisi, sorot tombol Simpan (Brew)
        Step7_CloseCrafting,         // 7. Minta pemain menutup Craft_panel, tunggu tertutup
        Step7_SelectHotbarSlot,      // 7b. Sorot slot tempat Gel Sabun Beku berada & minta dipilih
        Step7_DiscardPotionInfo,     // 7c. Tampilkan tips drag-drop buang ramuan dengan tombol Lanjut
        Step8_HarvestAllBubbles,     // 8. Munculkan 4 bubble & minta panen semua, tunggu selesai
        Step9_TowerHealthBar,        // 9. Munculkan & sorot Bar Darah Menara (20/20) sebelum wave dimulai
        Conclusion,                  // Pesan penutup sebelum pertarungan
        Completed                    // Tutorial selesai, kontrol normal
    }

    public enum EndingCutsceneState
    {
        None,
        Ending_Pause,                // 1. Jeda hening & fade-out BGM pertempuran
        Ending_Bubble,               // 2. Bubble dialog kemenangan Wizard
        Ending_ZoomAndVanish,        // 3. Smooth zoom-in ke Wizard & Wizard menghilang halus
        Ending_ShowPanel,            // 4. Jeda singkat lalu tampilkan GameoverPanel mode Victory
        Ending_Completed             // Sekuens ending selesai
    }

    /// <summary>
    /// Interactive Cinematic Opening & Guided Tutorial Manager (PrologueTutorialManager).
    /// Memandu pemain langkah demi langkah dari awal scene hingga siap memulai Wave 1.
    ///
    /// Aturan Teknis:
    ///   - Tanpa Coroutine (menggunakan state machine berbasis Update + Time.deltaTime / unscaledDeltaTime).
    ///   - Teks tajam menggunakan TextMeshProUGUI dengan font Cinzel SDF (UITextUtil.ApplyProjectFont).
    ///   - Cutout Spotlight dinamis (4 dimmer panels) mengisolasi target interaksi.
    ///   - Tombol skip [ESC] di pojok kanan atas untuk fleksibilitas pengujian.
    /// </summary>
    [DisallowMultipleComponent]
    public class PrologueTutorialManager : MonoBehaviour
    {
        public static PrologueTutorialManager Instance { get; private set; }

        [Header("Pengaturan Prologue")]
        [Tooltip("Apakah tutorial prolog otomatis berjalan saat scene dimulai")]
        public bool runTutorialOnStart = true;

        [Header("Referensi Scene (Auto-wire)")]
        public MarieCurieController marie;
        [Tooltip("Karakter Wizard di balkon")]
        public GameObject wizard;
        [Tooltip("Transform Wizard untuk animasi jalan intro (otomatis diambil dari Wizard jika kosong)")]
        [SerializeField] private Transform wizardTransform;
        public Camera mainCamera;
        public Arena25DCameraRig cameraRig;
        public WaveManager waveManager;
        public TowerPipeHarvester harvestPipes;
        public GameplayUIBridge uiBridge;
        public AlchemyManager alchemy;
        public ArenaThrowTargeting throwTargeting;

        [SerializeField] private float moveStepAdvanceDelay = 3f;
        private bool _hasMovedInStep;
        private float _moveStepTimer;

        [Header("Prefab Zombie Tutorial")]
        [Tooltip("Prefab Zombie Asam untuk opening sinematik")]
        public ZombieChemicalEntity tutorialZombiePrefab;
        public float tutorialZombieMoveSpeed = 0.35f;

        [Header("Pengaturan Sequence Prolog Intro (Tuning Inspector)")]
        [Tooltip("Durasi fade out Screen_Fade_Overlay (hitam -> transparan) di awal.")]
        [SerializeField] private float fadeOutDuration = 1.0f;
        [Tooltip("Durasi kamera menahan tampilan penuh seluruh arena setelah layar terbuka.")]
        [SerializeField] private float fullArenaHoldDuration = 2.0f;
        [Tooltip("Jeda singkat di balkon menara sebelum Wizard muncul setelah kamera zoom in.")]
        [SerializeField] private float delayBeforeWizardAppear = 0.4f;
        [Tooltip("Durasi fade in kemunculan Wizard.")]
        [SerializeField] private float wizardFadeInDuration = 0.8f;
        [Tooltip("Jarak langkah Wizard ke kiri di balkon saat intro.")]
        [SerializeField] private float wizardWalkLeftDistance = 0.8f;
        [Tooltip("Kecepatan jalan intro Wizard.")]
        [SerializeField] private float wizardWalkSpeed = 1.5f;
        [Tooltip("Centang jika sprite default Wizard menghadap kanan (flipX / scaleX negatif untuk hadap kiri).")]
        [SerializeField] private bool wizardFaceLeftFlipX = true;

        [Header("Pengaturan Sinematik Kamera")]
        public const float FixedCameraZ = -10f;
        public float balconyZoomSize = 3.60f;
        public float zombieZoomSize = 3.60f;
        public float defaultCameraSize = 4.80f;
        public float cameraPanSpeed = 2.8f;
        public float cameraZoomSpeed = 3.2f;
        [Tooltip("Orthographic size saat kamera zoom out overview arena.")]
        [SerializeField] private float overviewOrthoSize = 4.80f;
        [Tooltip("Orthographic size saat kamera zoom in ke zombie tutorial.")]
        [SerializeField] private float zombieZoomOrthoSize = 3.20f;
        [Tooltip("Orthographic size saat kamera fokus ke Wizard di balkon.")]
        [SerializeField] private float wizardFocusOrthoSize = 3.60f;
        [Tooltip("Kecepatan transisi posisi dan zoom kamera selama cutscene.")]
        [SerializeField] private float cameraTransitionSpeed = 3.5f;
        [Tooltip("Durasi standar transisi zoom & pan kamera selama cutscene (detik, 1.0f-1.4f).")]
        [SerializeField] private float cameraTransitionDuration = 1.2f;
        [Tooltip("Jeda singkat setelah zombie tutorial spawn sebelum kamera zoom in.")]
        [SerializeField] private float zombieAppearDelay = 0.4f;
        [Tooltip("Durasi kamera menahan sorotan pada zombie tutorial setelah sampai.")]
        [SerializeField] private float zombieZoomHoldDuration = 1.5f;

        [Header("Pengaturan Ending / Victory Cutscene")]
        [Tooltip("Jeda hening saat wave terakhir selesai sambil BGM bertarung fade-out (detik).")]
        [SerializeField] private float endingPauseDuration = 1.1f;
        [Tooltip("Dialog kemenangan Wizard pada speech bubble setelah Boss dikalahkan.")]
        [TextArea(2, 4)]
        [SerializeField] private string endingVictorySpeechText =
            "Syukurlah... akhirnya semua zombie dan bosnya berhasil dilumpuhkan! Laboratorium ini selamat!";
        [Tooltip("Durasi bubble kemenangan bertahan setelah selesai diketik (bisa dipercepat klik / Space).")]
        [SerializeField] private float endingBubbleHoldDuration = 3.0f;
        [Tooltip("Durasi smooth zoom-in kamera menuju Wizard di balkon (detik).")]
        [SerializeField] private float endingZoomDuration = 1.2f;
        [Tooltip("Orthographic size target saat kamera zoom-in ke Wizard di ending.")]
        [SerializeField] private float endingZoomOrthoSize = 3.0f;
        [Tooltip("Jeda singkat setelah kamera selesai zoom sebelum Wizard mulai menghilang (detik).")]
        [SerializeField] private float endingZoomHoldBeforeVanish = 0.25f;
        [Tooltip("Durasi fade-out alpha karakter Wizard sebelum dinonaktifkan (detik).")]
        [SerializeField] private float endingWizardVanishDuration = 0.65f;
        [Tooltip("Jeda hening setelah Wizard menghilang sebelum panel kemenangan Canvas/GameEnd muncul (detik).")]
        [SerializeField] private float endingPanelDelay = 1.0f;

        [Header("Referensi Background Arena")]
        public SpriteRenderer arenaBackgroundRenderer;

        [Header("Narasi & Dialog Sinematik (Typewriter)")]
        public string[] speechSentences = new string[]
        {
            "Oh tidak! Itu spesimen mutasi Asam (H+) milik Mr. Seven yang kabur dari laboratorium!",
            "Korosinya bisa melarutkan fondasi menara... Aku harus menetralkannya dengan senyawa Basa dan Pendingin!"
        };

        [TextArea(3, 6)]
        public string marieDialogueText =
            "Oh tidak! Itu spesimen mutasi Asam (H<size=70%><sup>+</sup></size>) milik Mr. Seven yang kabur dari laboratorium pusat kemarin!\n\n" +
            "Korosinya bisa melarutkan fondasi menara - aku harus menetralkannya dengan senyawa Basa kuat (OH<size=70%><sup>-</sup></size>) dan pendingin!";

        [Header("Teks Langkah Tutorial (Cinzel SDF)")]
        public string step1ScoutTitle = "BUANG ZOMBIE ASAM!";
        [TextArea(2, 4)]
        public string step1ScoutInstruction = "Zombie Asam (H+) menyerang menara! Klik Zombie Asam tersebut di arena untuk melempar ramuan Basa yang sudah siap di tanganmu dan hancurkan!";

        public string step1Title = "GERAKAN PENYIHIR DI BALKON";
        [TextArea(2, 4)]
        public string step1Instruction = "Gunakan tombol [A] dan [D] (atau Panah Kiri/Kanan) untuk menggerakkan karakter penyihir (Wizard) ke kiri dan ke kanan di sepanjang balkon menara!";

        public string step2Title = "PIPA DISTILASI MENARA";
        [TextArea(2, 4)]
        public string step2Instruction = "Pipa distilasi di menara akan memproduksi bahan kimia dasar. Gelembung panen baru akan muncul setelah kamu selesai meracik ramuan pertama!";

        public string step3aTitle = "DISPLAY BAHAN DASAR";
        [TextArea(2, 4)]
        public string step3aInstruction = "Pojok Kiri Bawah: Menampilkan persediaan 4 bahan kimia dasar (Basa, Pendingin, Asam, Katalis).";

        public string step3bTitle = "HOTBAR RAMUAN (SLOT 1-6)";
        [TextArea(2, 4)]
        public string step3bInstruction = "Hotbar: Tempat menyimpan 6 jenis ramuan siap lempar. Tekan angka [1]-[6] untuk memilih ramuan aktif!";

        public string step4Title = "MEJA PERACIKAN RAMUAN";
        [TextArea(2, 4)]
        public string step4Instruction = "Klik tombol lingkaran [Crafting] di tengah Hotbar (atau tekan tombol [C] / [Tab]) untuk membuka meja peracikan!";

        public string step5aTitle = "DAFTAR BAHAN DASAR";
        [TextArea(2, 4)]
        public string step5aInstruction = "1. Sisi Kiri: Daftar persediaan bahan dasar mentah yang siap ditarik (drag) ke dalam kuali.";

        public string step5bTitle = "SLOT KUALI PENCAMPUR";
        [TextArea(2, 4)]
        public string step5bInstruction = "2. Slot Kuali (slot1 & slot2): Tempat mencampur 2 bahan kimia untuk bereaksi membentuk ramuan baru.";

        public string step5cTitle = "INDIKATOR PH & HASIL";
        [TextArea(2, 4)]
        public string step5cInstruction = "3. Indikator pH & Hasil: Memantau derajat keasaman (pH 0-14) dan pratinjau ramuan yang terbentuk.";

        public string step5dTitle = "TAB RESEP LABORATORIUM";
        [TextArea(2, 4)]
        public string step5dInstruction = "4. Tab RESEP: Membuka laci panduan formula ramuan dan kelemahan monster. Klik kartu atau tab untuk membaca panduan!";

        public string step6DragTitle = "PRAKTEK RACIK RAMUAN";
        [TextArea(2, 4)]
        public string step6DragInstruction = "Tarik (drag) 1x Bahan Basa (Biru) dan 1x Bahan Pendingin (Cyan) ke dalam kedua slot kuali (slot1 & slot2)!";

        public string step6BrewTitle = "SIMPAN RAMUAN KE HOTBAR";
        [TextArea(2, 4)]
        public string step6BrewInstruction = "Campuran siap bereaksi! Klik kotak [Hasil] untuk meracik Gel Sabun Beku ke dalam Hotbar!";

        public string step7CloseTitle = "TUTUP PANEL CRAFTING";
        [TextArea(2, 4)]
        public string step7CloseInstruction = "Ramuan berhasil dibuat! Sekarang tutup panel Crafting dengan tombol [Close] (atau tekan [C] / [Tab]) untuk kembali ke menara.";

        public string step7SelectHotbarTitle = "PILIH SLOT HOTBAR";
        [TextArea(2, 4)]
        public string step7SelectHotbarInstruction = "Ramuanmu masuk ke slot Hotbar! Klik slot tersebut (atau tekan angka 1–6) untuk memilih ramuan yang siap dilempar.";

        public string step7DiscardInfoTitle = "TIPS: BUANG RAMUAN";
        [TextArea(2, 4)]
        public string step7DiscardInfoInstruction = "Setiap slot menampung maksimal 8 ramuan. Jika ingin mengosongkan slot, drag & drop ikon slot ke area mana pun di luar kotak untuk membuang 1x ramuan.";

        public string step8HarvestTitle = "PANEN GELEMBUNG MENARA";
        [TextArea(3, 6)]
        public string step8HarvestInstruction = "Pipa distilasi di atas menara menghasilkan 4 bahan kimia dasar (Basa, Pendingin, Asam, Katalis) secara berkala. Gelembung yang muncul bisa diklik untuk memanen dan mengisi ulang stok bahan.\n\nSekarang, klik keempat gelembung yang muncul di atas menara untuk memanennya!";

        public string step9TowerHealthTitle = "BAR DARAH MENARA";
        [TextArea(2, 4)]
        public string step9TowerHealthInstruction = "Ini adalah Bar Darah Menara (20/20). Jaga agar tidak habis diserang zombie! Jika darah menara habis, pertahanan runtuh dan permainan berakhir.";

        public string conclusionTitle = "PERSIAPAN SELESAI!";
        [TextArea(2, 4)]
        public string conclusionInstruction = "Ramuan Gel Sabun Beku siap di Hotbar Slot 1! Pilih slot 1 lalu klik jalur arena untuk melemparkannya ke arah Zombie Asam!";

        [Header("Label UI Tutorial (bisa diedit di Inspector)")]
        [Tooltip("Judul gelembung dialog Marie Curie.")]
        public string speechBubbleTitle = "MARIE CURIE  -  WIZARD ALKEMIS";
        [Tooltip("Format badge langkah. {0} = nomor langkah, {1} = total langkah.")]
        public string stepBadgeFormat = "LANGKAH {0} DARI {1}";
        [Tooltip("Label tombol lanjut pada kotak instruksi.")]
        public string continueLabelText = "LANJUT  [SPACE]";
        [Tooltip("Label tombol lewati tutorial.")]
        public string skipButtonLabel = "LEWATI TUTORIAL  [ESC]";

        [Header("Warna Tema Spotlight & UI")]
        public Color goldAccentColor = new Color(1f, 0.88f, 0.45f, 1f); // #FFE073
        public Color darkPanelColor = new Color(0.08f, 0.10f, 0.14f, 0.94f);
        [Range(0f, 0.45f)]
        public float spotlightDimmerAlpha = 0.38f;
        public Color dimmerColor = new Color(0.02f, 0.02f, 0.04f, 0.38f);

        // ------------------------------------------------------------------
        // Runtime State
        // ------------------------------------------------------------------

        public PrologueState CurrentState { get; private set; } = PrologueState.NotStarted;
        public EndingCutsceneState CurrentEndingState { get; private set; } = EndingCutsceneState.None;
        public bool IsEndingCutsceneActive
        {
            get
            {
                return CurrentEndingState != EndingCutsceneState.None &&
                       CurrentEndingState != EndingCutsceneState.Ending_Completed;
            }
        }

        float _stateTimer;
        Vector3 _camStartPos;
        Vector3 _camTargetPos;
        float _camStartSize;
        float _camTargetSize;
        float _camTransitionDuration = 1.2f;
        float _camTransitionElapsed;
        Vector3 _camFollowVelocity;
        bool _isCamMoving;

        ZombieChemicalEntity _spawnedScoutZombie;
        PathFollower25D _zombiePathFollower;

        // Tracking aksi pemain untuk melangkah
        bool _playerMovedWizardLeft;
        bool _playerMovedWizardRight;
        float _wizardStartX;
        const float MinWizardMoveDistance = 0.5f;

        // Tracking langkah lempar zombie scout
        bool _scoutDead;
        float _scoutDeathTimer;
        int _lastScoutPotionStock;
        float _scoutMissTimer;
        const float ScoutMissReGiveDelay = 1.5f;
        const float ScoutDeathPause = 0.6f;

        // Tracking sequence intro cutscene
        Vector3 _wizardInitialPos;
        Vector3 _wizardInitialScale = Vector3.one;
        bool _hasWizardInitialState;
        float _wizardWalkTargetX;
        float _wizardAppearTimer;
        float _zombieZoomHoldTimer;
        bool _introSpeechStarted;

        // Tracking sequence Ending / Victory Cutscene (tanpa Coroutine, berbasis Time.deltaTime)
        float _endingStateTimer;
        string _endingSpeechSanitized;
        int _endingBubbleCharIndex;
        float _endingBubbleTypeTimer;
        bool _endingBubbleTypingDone;
        float _endingBubbleHoldTimer;
        bool _endingBubbleFadingOut;
        float _endingBubbleAlpha;
        Vector3 _endingCamStartPos;
        Vector3 _endingCamTargetPos;
        float _endingCamStartSize;
        float _endingCamTargetSize;
        float _endingZoomElapsed;
        bool _endingZoomActive;
        bool _endingZoomFinished;
        float _endingVanishDelayTimer;
        float _endingVanishElapsed;

        [Header("Referensi UI Tutorial (Permanent Scene Hierarchy)")]
        [Tooltip("Canvas root UI Tutorial Prolog")]
        public Canvas tutorialCanvas;

        [Header("Cutout Spotlight & Dimmer Panels")]
        [Tooltip("Panel dimmer sisi atas lubang spotlight")]
        public RectTransform dimmerTop;
        [Tooltip("Panel dimmer sisi bawah lubang spotlight")]
        public RectTransform dimmerBottom;
        [Tooltip("Panel dimmer sisi kiri lubang spotlight")]
        public RectTransform dimmerLeft;
        [Tooltip("Panel dimmer sisi kanan lubang spotlight")]
        public RectTransform dimmerRight;
        [Tooltip("Panel dimmer layar penuh saat gelap total (opsional)")]
        public RectTransform dimmerFull;
        [Tooltip("Bingkai emas berlubang untuk menyorot target spotlight")]
        public RectTransform spotlightFrame;
        [Tooltip("4 garis tepi bingkai spotlight untuk efek animasi pulse (opsional)")]
        public Image[] spotlightBorders;

        [Header("Screen Fade Overlay")]
        [Tooltip("Image overlay hitam untuk transisi fade-in di awal cutscene")]
        public Image screenFadeOverlay;

        [Header("Balon Dialog Marie (Speech Bubble)")]
        [Tooltip("Root GameObject balon dialog Marie Curie")]
        public GameObject speechBubbleRoot;
        [Tooltip("CanvasGroup balon dialog untuk kontrol transparansi fade")]
        public CanvasGroup speechBubbleCanvasGroup;
        [Tooltip("Teks judul pembicara pada balon dialog")]
        public TextMeshProUGUI speechBubbleTitleText;
        [Tooltip("Teks isi percakapan pada balon dialog (efek typewriter)")]
        public TextMeshProUGUI speechBubbleBodyText;

        [Header("Kotak Instruksi Tutorial (Instruction Box)")]
        [Tooltip("Root GameObject kotak instruksi langkah tutorial")]
        public GameObject instructionBoxRoot;
        [Tooltip("Teks badge nomor langkah (misal: 'LANGKAH 1 DARI 8')")]
        public TextMeshProUGUI instructionStepBadge;
        [Tooltip("Teks judul instruksi langkah tutorial")]
        public TextMeshProUGUI instructionTitleText;
        [Tooltip("Teks instruksi detail tutorial")]
        public TextMeshProUGUI instructionBodyText;
        [Tooltip("Tombol Lanjut pada kotak instruksi (untuk step tour)")]
        public Button instructionContinueButton;
        [Tooltip("Label teks tombol Lanjut (misal: 'LANJUT [SPACE]')")]
        public TextMeshProUGUI instructionContinueLabel;

        [Header("Tombol Lewati Tutorial (Skip Button)")]
        [Tooltip("Root GameObject tombol lewati tutorial (pojok kanan atas)")]
        public GameObject skipButtonRoot;
        [Tooltip("Komponen Button tombol lewati tutorial")]
        public Button skipButton;

        [Header("Referensi HUD Eksternal")]
        [Tooltip("Tombol Pause di HUD yang disembunyikan selama tutorial prolog berlangsung.")]
        [SerializeField] private GameObject pauseButtonObject;
        [Tooltip("World-Space Canvas Health Bar Menara (Tower_Body/canvashealthbar).")]
        [SerializeField] private GameObject towerHealthBarCanvasObject;
        [Tooltip("RectTransform Slider Health Bar Menara untuk target cutout spotlight.")]
        [SerializeField] private RectTransform towerHealthBarTarget;

        // Internal Cached References
        Canvas _tutorialCanvas;
        RectTransform _canvasRt;
        RectTransform _dimmerTop;
        RectTransform _dimmerBottom;
        RectTransform _dimmerLeft;
        RectTransform _dimmerRight;
        RectTransform _dimmerFull;
        RectTransform _spotlightFrameRt;
        Image[] _spotlightBorders;
        Image _screenFadeOverlay;
        GameObject _speechBubbleRoot;
        RectTransform _speechBubbleRt;
        CanvasGroup _speechBubbleCg;
        TextMeshProUGUI _speechBubbleTitleText;
        TextMeshProUGUI _speechBubbleBodyText;

        int _currentSentenceIndex;
        int _currentCharIndex;
        float _typewriterTimer;
        float _sentencePauseTimer;
        bool _isSentenceComplete;
        bool _isFadingOutBubble;
        float _bubbleFadeAlpha;
        GameObject _instructionBoxRoot;
        RectTransform _instructionBoxRt;
        TextMeshProUGUI _instructionStepBadge;
        TextMeshProUGUI _instructionTitleText;
        TextMeshProUGUI _instructionBodyText;
        Button _instructionContinueButton;
        TextMeshProUGUI _instructionContinueLabel;
        GameObject _skipButtonRoot;
        Button _skipButton;

        RectTransform _currentSpotlightTarget;
        Vector2 _currentSpotlightPadding;
        bool _spotlightActive;
        float _spotlightPulseTimer;
        int _lastScreenWidth;
        int _lastScreenHeight;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            EnsureArenaActive();
            ResolveReferences();
            HideMariePlaceholder();
        }

        void Start()
        {
            EnsureArenaActive();
            ResolveReferences();
            BindTutorialUI();
            HideMariePlaceholder();

            if (runTutorialOnStart)
            {
                StartPrologueTutorial();
            }
        }

        void Update()
        {
            if (IsEndingCutsceneActive)
            {
                UpdateEndingCutscene();
                return;
            }

            if (CurrentState == PrologueState.NotStarted || CurrentState == PrologueState.Completed)
                return;

            EnsureArenaActive();

            // Kunci mutlak Z kamera pada -10f di setiap frame
            if (mainCamera != null && Mathf.Abs(mainCamera.transform.position.z - FixedCameraZ) > 0.001f)
            {
                Vector3 camPos = mainCamera.transform.position;
                camPos.z = FixedCameraZ;
                mainCamera.transform.position = camPos;
            }

            float dt = Time.unscaledDeltaTime;
            float introDt = Time.timeScale > 0f ? Time.deltaTime : dt;
            _stateTimer += IsIntroCutsceneState(CurrentState) ? introDt : dt;

            if (_spotlightActive && _currentSpotlightTarget != null &&
                (Screen.width != _lastScreenWidth || Screen.height != _lastScreenHeight))
            {
                UpdateCutoutDimmer(_currentSpotlightPadding);
            }
            HandleSpotlightPulse(dt);
            HandleGlobalInput();

            UpdateStateMachine(IsIntroCutsceneState(CurrentState) ? introDt : dt);
        }

        static bool IsIntroCutsceneState(PrologueState state)
        {
            return state == PrologueState.Intro1_FadeOutScreen ||
                   state == PrologueState.Intro1b_HoldFullArena ||
                   state == PrologueState.Intro2_DelayAndWizardFadeIn ||
                   state == PrologueState.Intro3_WizardWalkLeft ||
                   state == PrologueState.Intro4_CameraZoomOutFirst ||
                   state == PrologueState.Intro5_SpawnTutorialZombie ||
                   state == PrologueState.Intro6_CameraZoomInZombie ||
                   state == PrologueState.Intro7_CameraZoomOutSecond ||
                   state == PrologueState.Intro8_WizardFocusAndSpeech;
        }

        /// <summary>
        /// True ketika tutorial berada pada tahap tur &amp; praktik di dalam Craft_panel (Step 5 - Step 6),
        /// sehingga panel crafting tidak boleh tertutup sebelum ramuan selesai diracik (anti-softlock).
        /// </summary>
        public static bool IsCraftPanelLockedByTutorial()
        {
            if (Instance == null)
                return false;

            PrologueState s = Instance.CurrentState;
            return s == PrologueState.Step5_Tour_Stock ||
                   s == PrologueState.Step5_Tour_Cauldron ||
                   s == PrologueState.Step5_Tour_PHResult ||
                   s == PrologueState.Step5_Tour_RecipeDrawer ||
                   s == PrologueState.Step6_DragIngredients ||
                   s == PrologueState.Step6_ClickBrew;
        }

        void EnsureCraftPanelOpenForTutorialStep()
        {
            if (uiBridge != null && uiBridge.craftPanel != null && !uiBridge.craftPanel.activeSelf)
            {
                uiBridge.OpenCraftPanel();
            }
        }

        void LateUpdate()
        {
            if (IsEndingCutsceneActive)
            {
                ApplyEndingCameraInLateUpdate(Time.unscaledDeltaTime);
                ApplyCameraBoundsConstraint();
                return;
            }

            if (CurrentState == PrologueState.NotStarted || CurrentState == PrologueState.Completed)
                return;

            ApplyPrologueCameraInLateUpdate(Time.unscaledDeltaTime);
            ApplyCameraBoundsConstraint();
        }

        public void ResolveReferences()
        {
            if (wizard == null) wizard = GameObject.Find("Wizard");
            if (wizardTransform == null && wizard != null) wizardTransform = wizard.transform;
            if (wizard == null && wizardTransform != null) wizard = wizardTransform.gameObject;
            if (wizard != null && wizard.GetComponent<WizardController>() == null)
            {
                wizard.AddComponent<WizardController>();
            }
            if (mainCamera == null) mainCamera = Camera.main;
            if (cameraRig == null) cameraRig = FindObjectOfType<Arena25DCameraRig>();
            if (marie == null) marie = FindObjectOfType<MarieCurieController>();
            if (waveManager == null) waveManager = FindObjectOfType<WaveManager>();
            if (harvestPipes == null) harvestPipes = FindObjectOfType<TowerPipeHarvester>();
            if (uiBridge == null) uiBridge = GameplayUIBridge.Instance ?? FindObjectOfType<GameplayUIBridge>();
            if (alchemy == null) alchemy = AlchemyManager.Instance ?? FindObjectOfType<AlchemyManager>();
            if (throwTargeting == null) throwTargeting = FindObjectOfType<ArenaThrowTargeting>();
            if (arenaBackgroundRenderer == null) arenaBackgroundRenderer = GetArenaBackgroundRenderer();

            if (tutorialZombiePrefab == null && waveManager != null && waveManager.waves != null && waveManager.waves.Count > 0)
            {
                if (waveManager.waves[0].entries != null && waveManager.waves[0].entries.Length > 0)
                {
                    tutorialZombiePrefab = waveManager.waves[0].entries[0].prefab;
                }
            }

            ResolveUIReferences();
            ResolvePauseButtonObject();
            ResolveTowerHealthBarReferences();
            BindTutorialUI();
        }

        void ResolveTowerHealthBarReferences()
        {
            if (towerHealthBarCanvasObject == null)
            {
                GameObject found = GameObject.Find("Tower_Body/canvashealthbar");
                if (found == null)
                    found = GameObject.Find("canvashealthbar");
                if (found == null)
                {
                    Canvas[] allCanvases = FindObjectsOfType<Canvas>(true);
                    for (int i = 0; i < allCanvases.Length; i++)
                    {
                        if (allCanvases[i] != null &&
                            allCanvases[i].gameObject.name.Equals("canvashealthbar", StringComparison.OrdinalIgnoreCase))
                        {
                            found = allCanvases[i].gameObject;
                            break;
                        }
                    }
                }
                towerHealthBarCanvasObject = found;
            }

            if (towerHealthBarTarget == null && towerHealthBarCanvasObject != null)
            {
                Slider slider = towerHealthBarCanvasObject.GetComponentInChildren<Slider>(true);
                if (slider != null)
                    towerHealthBarTarget = slider.GetComponent<RectTransform>();
                else
                    towerHealthBarTarget = towerHealthBarCanvasObject.GetComponent<RectTransform>();
            }
        }

        void ResolvePauseButtonObject()
        {
            if (pauseButtonObject != null)
                return;

            GameplayUIBridge bridge = uiBridge != null ? uiBridge : GameplayUIBridge.Instance;
            if (bridge != null && bridge.pauseOpenButton != null)
                pauseButtonObject = bridge.pauseOpenButton.gameObject;
        }

        // ------------------------------------------------------------------
        // Inisialisasi Tutorial
        // ------------------------------------------------------------------

        public void EnsureArenaActive()
        {
            GameObject arenaGo = GameObject.Find("Arena_25D");
            if (arenaGo == null)
            {
                ArenaThrowTargeting targeting = FindObjectOfType<ArenaThrowTargeting>(true);
                if (targeting != null) arenaGo = targeting.gameObject;
            }
            if (arenaGo != null)
            {
                arenaGo.SetActive(true);
                Transform env = arenaGo.transform.Find("Environment_Layers");
                if (env != null)
                {
                    env.gameObject.SetActive(true);
                    for (int i = 0; i < env.childCount; i++)
                    {
                        Transform child = env.GetChild(i);
                        if (child.name == "BG_Arena" || child.name == "Tower_Body" || child.name == "Tower_Balcony")
                        {
                            child.gameObject.SetActive(true);
                        }
                    }
                }
            }
        }

        public void StartPrologueTutorial()
        {
            Time.timeScale = 1f;
            EnsureArenaActive();
            ResolveReferences();
            BindTutorialUI();

            GameAudioManager.Instance?.StopExternalMenuAudio();
            GameAudioManager.Instance?.EnsurePrologueBGMStartedFresh();

            // Tahan ZombieIntroSpotlight agar tidak muncul mendahului/menimpa tutorial prolog
            ZombieIntroSpotlight.IsPausedByTutorial = true;

            // Kamera langsung menampilkan seluruh arena secara penuh sejak awal (sebelum layar hitam dibuka)
            if (cameraRig != null)
            {
                cameraRig.enabled = false;
            }
            Vector3 fullArenaPos = GetArenaCenterWorldPos();
            fullArenaPos.z = FixedCameraZ;
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera != null)
            {
                float fullArenaZoom = ClampCameraZoom(overviewOrthoSize > 0f ? overviewOrthoSize : defaultCameraSize);
                mainCamera.orthographicSize = fullArenaZoom;
                mainCamera.transform.position = ClampCameraPositionToBounds(fullArenaPos, fullArenaZoom);
            }

            // Pastikan seluruh dimmer spotlight nonaktif total (alpha = 0f) di awal sinematik
            ClearCutoutSpotlight();

            // Tahan WaveManager
            if (waveManager != null)
            {
                waveManager.isPausedByTutorial = true;
            }

            // Matikan lemparan sembarangan selama prolog
            if (throwTargeting != null)
            {
                throwTargeting.enabled = false;
            }

            // Matikan pergerakan manual Marie Curie di awal
            if (marie != null)
            {
                marie.enableInput = false;
            }

            // Sembunyikan UI HUD utama & tombol pause selama tutorial
            if (uiBridge != null)
            {
                if (uiBridge.bottomPanel != null) uiBridge.bottomPanel.SetActive(false);
                if (uiBridge.topPanel != null) uiBridge.topPanel.SetActive(false);
                if (uiBridge.hotbarRoot != null) uiBridge.hotbarRoot.SetActive(false);
                if (uiBridge.craftPanel != null) uiBridge.craftPanel.SetActive(false);
            }
            ResolvePauseButtonObject();
            if (pauseButtonObject != null)
                pauseButtonObject.SetActive(false);

            // Sembunyikan Health Bar menara selama awal tutorial hingga langkah terakhir
            ResolveTowerHealthBarReferences();
            if (towerHealthBarCanvasObject != null)
                towerHealthBarCanvasObject.SetActive(false);

            // Sembunyikan pipa panen sementara & hentikan produksi bubble selama tutorial awal
            if (harvestPipes != null)
            {
                harvestPipes.productionEnabled = false;
                harvestPipes.gameObject.SetActive(false);
            }

            // Stok awal 4 bahan dasar = masing-masing 1 (cukup untuk 1x peracikan tutorial).
            if (alchemy != null && alchemy.ingredientStock != null)
            {
                for (int i = 0; i < alchemy.ingredientStock.Length && i < 4; i++)
                    alchemy.ingredientStock[i] = 1;
            }

            // Sembunyikan / nonaktifkan placeholder kotak merah Marie
            HideMariePlaceholder();

            // State 1: Menara kosong tanpa Wizard (Wizard disembunyikan & kontrol dinonaktifkan selama intro)
            Transform wizT = GetWizardTransform();
            if (wizT != null)
            {
                _wizardInitialPos = wizT.position;
                _wizardInitialScale = wizT.localScale;
                _hasWizardInitialState = true;

                var wc = wizT.GetComponent<WizardController>();
                if (wc != null)
                {
                    wc.enableInput = false;
                    wc.enabled = false;
                }
            }
            SetWizardWalkAnimation(false);
            SetWizardAlpha(0f);

            // Sembunyikan pop-up instruksi, bubble dialog, dan tombol skip saat layar masih hitam pekat
            if (_instructionBoxRoot != null) _instructionBoxRoot.SetActive(false);
            if (_skipButtonRoot != null) _skipButtonRoot.SetActive(false);
            if (_speechBubbleRoot != null) _speechBubbleRoot.SetActive(false);

            // Layar hitam pekat untuk fade-out pembuka
            if (_screenFadeOverlay != null)
            {
                _screenFadeOverlay.gameObject.SetActive(true);
                _screenFadeOverlay.raycastTarget = true;
                _screenFadeOverlay.color = Color.black;
            }

            _introSpeechStarted = false;
            _wizardAppearTimer = 0f;
            _zombieZoomHoldTimer = 0f;

            // Mulai State 1 — Fade Out Layar Pembuka dengan tampilan seluruh arena penuh
            ChangeState(PrologueState.Intro1_FadeOutScreen);
        }

        // ------------------------------------------------------------------
        // State Machine Loop
        // ------------------------------------------------------------------

        void UpdateStateMachine(float dt)
        {
            switch (CurrentState)
            {
                case PrologueState.Intro1_FadeOutScreen:
                    // State 1: Fade out Screen_Fade_Overlay (alpha 1 -> 0) menampilkan seluruh arena penuh tanpa Wizard
                    float fadeOutDur = Mathf.Max(0.05f, fadeOutDuration);
                    float fadeOutProgress = Mathf.Clamp01(_stateTimer / fadeOutDur);
                    if (_screenFadeOverlay != null)
                    {
                        _screenFadeOverlay.color = new Color(0f, 0f, 0f, 1f - fadeOutProgress);
                    }

                    if (fadeOutProgress >= 1f)
                    {
                        if (_screenFadeOverlay != null)
                        {
                            _screenFadeOverlay.color = new Color(0f, 0f, 0f, 0f);
                            _screenFadeOverlay.raycastTarget = false;
                            _screenFadeOverlay.gameObject.SetActive(false);
                        }

                        // Aktifkan Skip_Button sejak awal cutscene setelah layar terbuka
                        if (_skipButtonRoot != null)
                            _skipButtonRoot.SetActive(true);

                        ChangeState(PrologueState.Intro1b_HoldFullArena);
                    }
                    break;

                case PrologueState.Intro1b_HoldFullArena:
                    // State 1b: Tahan pemandangan seluruh arena secara penuh selama ~2 detik
                    if (_stateTimer >= Mathf.Max(0f, fullArenaHoldDuration))
                    {
                        Vector3 balconyTarget = GetBalconyWorldPos();
                        balconyTarget.z = FixedCameraZ;
                        float targetZoom = wizardFocusOrthoSize > 0f ? wizardFocusOrthoSize : balconyZoomSize;
                        StartCameraTransition(balconyTarget, targetZoom, 1.0f);
                        _wizardAppearTimer = 0f;
                        ChangeState(PrologueState.Intro2_DelayAndWizardFadeIn);
                    }
                    break;

                case PrologueState.Intro2_DelayAndWizardFadeIn:
                    // State 2: Tunggu kamera zoom in ke balkon menara, lalu Wizard fade in halus (0 -> 1)
                    if (_isCamMoving)
                    {
                        SetWizardAlpha(0f);
                        break;
                    }

                    _wizardAppearTimer += dt;
                    if (_wizardAppearTimer < delayBeforeWizardAppear)
                    {
                        SetWizardAlpha(0f);
                        break;
                    }

                    float fadeInDur = Mathf.Max(0.05f, wizardFadeInDuration);
                    float fadeInElapsed = _wizardAppearTimer - delayBeforeWizardAppear;
                    float fadeInProgress = Mathf.Clamp01(fadeInElapsed / fadeInDur);
                    SetWizardAlpha(fadeInProgress);
                    SetWizardWalkAnimation(false);

                    if (fadeInProgress >= 1f)
                    {
                        SetWizardAlpha(1f);
                        Transform wt = GetWizardTransform();
                        float startX = wt != null ? wt.position.x : 0f;
                        _wizardWalkTargetX = startX - Mathf.Abs(wizardWalkLeftDistance);
                        SetWizardFacingLeft();
                        ChangeState(PrologueState.Intro3_WizardWalkLeft);
                    }
                    break;

                case PrologueState.Intro3_WizardWalkLeft:
                    // State 3: Wizard jalan sedikit ke kiri di balkon sambil menghadap ke kiri
                    SetWizardFacingLeft();
                    Transform walkT = GetWizardTransform();
                    if (walkT == null || Mathf.Abs(wizardWalkLeftDistance) <= 0.001f)
                    {
                        SetWizardWalkAnimation(false);
                        StartCameraTransition(GetArenaCenterWorldPos(), overviewOrthoSize, 1.0f);
                        ChangeState(PrologueState.Intro4_CameraZoomOutFirst);
                        break;
                    }

                    SetWizardWalkAnimation(true);
                    Vector3 wPos = walkT.position;
                    wPos.x = Mathf.MoveTowards(wPos.x, _wizardWalkTargetX, Mathf.Max(0.1f, wizardWalkSpeed) * dt);
                    walkT.position = wPos;

                    if (Mathf.Abs(wPos.x - _wizardWalkTargetX) <= 0.005f)
                    {
                        wPos.x = _wizardWalkTargetX;
                        walkT.position = wPos;
                        SetWizardWalkAnimation(false);
                        SetWizardFacingLeft();

                        StartCameraTransition(GetArenaCenterWorldPos(), overviewOrthoSize, 1.0f);
                        ChangeState(PrologueState.Intro4_CameraZoomOutFirst);
                    }
                    break;

                case PrologueState.Intro4_CameraZoomOutFirst:
                    // State 4: Kamera zoom out pertama agar jalur datangnya zombie terlihat
                    if (!_isCamMoving)
                    {
                        ChangeState(PrologueState.Intro5_SpawnTutorialZombie);
                    }
                    break;

                case PrologueState.Intro5_SpawnTutorialZombie:
                    // State 5: Spawn zombie tutorial + jeda singkat sebelum kamera zoom in ke zombie
                    if (_zombiePathFollower != null)
                    {
                        _zombiePathFollower.moveSpeed = tutorialZombieMoveSpeed;
                    }

                    if (_spawnedScoutZombie == null)
                    {
                        // Fallback jika prefab zombie tidak tersedia: tetap di framing penuh arena
                        float fullArenaSize = defaultCameraSize > 0f ? defaultCameraSize : overviewOrthoSize;
                        StartCameraTransition(GetArenaCenterWorldPos(), fullArenaSize, cameraTransitionDuration);
                        _introSpeechStarted = false;
                        ChangeState(PrologueState.Intro8_WizardFocusAndSpeech);
                        break;
                    }

                    if (_stateTimer >= zombieAppearDelay)
                    {
                        Vector3 zTarget = _spawnedScoutZombie.transform.position;
                        zTarget.z = FixedCameraZ;
                        StartCameraTransition(zTarget, zombieZoomOrthoSize, 1.0f);
                        _zombieZoomHoldTimer = 0f;
                        ChangeState(PrologueState.Intro6_CameraZoomInZombie);
                    }
                    break;

                case PrologueState.Intro6_CameraZoomInZombie:
                    // State 6: Kamera zoom in menyorot zombie tutorial lalu hold beberapa saat
                    if (_zombiePathFollower != null)
                    {
                        _zombiePathFollower.moveSpeed = tutorialZombieMoveSpeed;
                    }

                    if (_spawnedScoutZombie != null)
                    {
                        Vector3 zPos = _spawnedScoutZombie.transform.position;
                        zPos.z = FixedCameraZ;
                        _camTargetPos = ClampCameraPositionToBounds(zPos, _camTargetSize);
                    }

                    if (!_isCamMoving)
                    {
                        _zombieZoomHoldTimer += dt;
                        if (_zombieZoomHoldTimer >= zombieZoomHoldDuration)
                        {
                            float fullArenaSize = defaultCameraSize > 0f ? defaultCameraSize : overviewOrthoSize;
                            StartCameraTransition(GetArenaCenterWorldPos(), fullArenaSize, cameraTransitionDuration);
                            ChangeState(PrologueState.Intro7_CameraZoomOutSecond);
                        }
                    }
                    break;

                case PrologueState.Intro7_CameraZoomOutSecond:
                    // State 7: Kamera zoom out kedua kembali ke framing penuh arena
                    if (_zombiePathFollower != null)
                    {
                        _zombiePathFollower.moveSpeed = 0f;
                    }

                    if (!_isCamMoving)
                    {
                        // Tetap di framing penuh arena — tidak ada zoom-in ulang ke Wizard
                        _introSpeechStarted = false;
                        ChangeState(PrologueState.Intro8_WizardFocusAndSpeech);
                    }
                    break;

                case PrologueState.Intro8_WizardFocusAndSpeech:
                    // State 8: Kamera bertahan di framing penuh arena, tampilkan Marie_SpeechBubble ("Oh tidak!...")
                    if (_zombiePathFollower != null)
                    {
                        _zombiePathFollower.moveSpeed = 0f;
                    }

                    if (!_isCamMoving && !_introSpeechStarted)
                    {
                        _introSpeechStarted = true;
                        SetWizardFacingLeft();
                        StartAutomaticSpeechBubble();
                    }

                    if (_introSpeechStarted)
                    {
                        UpdateSpeechBubblePosition();
                        UpdateAutomaticSpeechBubble(dt);
                    }
                    break;

                case PrologueState.Step1_ScoutZombie:
                    UpdateScoutZombieStep(dt);
                    break;

                case PrologueState.Step1_CameraPan:
                    if (Time.timeScale != 1f)
                        Time.timeScale = 1f;

                    if (cameraRig == null)
                        cameraRig = FindObjectOfType<Arena25DCameraRig>();
                    if (cameraRig != null && !cameraRig.enabled)
                    {
                        cameraRig.enabled = true;
                    }

                    if (wizard == null)
                        wizard = GameObject.Find("Wizard");
                    if (wizard != null)
                    {
                        var wc = wizard.GetComponent<WizardController>();
                        if (wc == null) wc = wizard.AddComponent<WizardController>();
                        if (!wc.enabled || !wc.enableInput)
                        {
                            wc.enabled = true;
                            wc.enableInput = true;
                        }
                    }

                    if (!_isCamMoving)
                    {
                        // Tampilkan Top_panel HUD
                        if (uiBridge != null && uiBridge.topPanel != null)
                            uiBridge.topPanel.SetActive(true);

                        // Pantau pergerakan karakter Wizard ke kiri dan/atau ke kanan
                        if (wizard != null)
                        {
                            float deltaX = wizard.transform.position.x - _wizardStartX;
                            if (deltaX <= -MinWizardMoveDistance)
                                _playerMovedWizardLeft = true;
                            if (deltaX >= MinWizardMoveDistance)
                                _playerMovedWizardRight = true;
                        }

                        ShowInstructionBox(2, 8, step1Title, step1Instruction, false, null);

                        if (!_hasMovedInStep && (_playerMovedWizardLeft || _playerMovedWizardRight))
                        {
                            _hasMovedInStep = true;
                            _moveStepTimer = 0f;
                        }

                        if (_hasMovedInStep)
                        {
                            _moveStepTimer += dt;
                            if (_moveStepTimer >= moveStepAdvanceDelay)
                            {
                                ChangeState(PrologueState.Step3_IntroHUD_BottomPanel);
                            }
                        }
                    }
                    break;

                case PrologueState.Step3_IntroHUD_BottomPanel:
                    // Munculkan Bottom_panel & Hotbar
                    if (uiBridge != null)
                    {
                        if (uiBridge.bottomPanel != null) uiBridge.bottomPanel.SetActive(true);
                        if (uiBridge.hotbarRoot != null) uiBridge.hotbarRoot.SetActive(true);
                    }

                    // Sorot pojok kiri bawah (Bottom_panel)
                    if (uiBridge != null && uiBridge.bottomPanel != null)
                    {
                        HighlightRectTransform(uiBridge.bottomPanel.GetComponent<RectTransform>());
                    }
                    ShowInstructionBox(3, 8, step3aTitle, step3aInstruction, true, () => {
                        ChangeState(PrologueState.Step3_IntroHUD_Hotbar);
                    });
                    break;

                case PrologueState.Step3_IntroHUD_Hotbar:
                    // Sorot Hotbar
                    if (uiBridge != null && uiBridge.hotbarRoot != null)
                    {
                        HighlightRectTransform(uiBridge.hotbarRoot.GetComponent<RectTransform>());
                    }
                    ShowInstructionBox(3, 8, step3bTitle, step3bInstruction, true, () => {
                        ChangeState(PrologueState.Step4_ClickCraftButton);
                    });
                    break;

                case PrologueState.Step4_ClickCraftButton:
                    // Sorot tombol lingkaran Crafting di tengah Hotbar
                    if (uiBridge != null && uiBridge.centerBrewButton != null)
                    {
                        HighlightRectTransform(uiBridge.centerBrewButton.GetComponent<RectTransform>());
                    }
                    ShowInstructionBox(4, 8, step4Title, step4Instruction, false, null);

                    // Wajib tunggu pemain membuka Craft_panel
                    if (uiBridge != null && uiBridge.craftPanel != null && uiBridge.craftPanel.activeSelf)
                    {
                        ChangeState(PrologueState.Step5_Tour_Stock);
                    }
                    break;

                case PrologueState.Step5_Tour_Stock:
                    EnsureCraftPanelOpenForTutorialStep();
                    // Sorot panel bahan dasar di kiri Craft_panel
                    Transform leftSub = uiBridge != null && uiBridge.craftPanel != null ? uiBridge.craftPanel.transform.Find("Resep") : null;
                    if (leftSub != null) HighlightRectTransform(leftSub as RectTransform);

                    ShowInstructionBox(5, 8, step5aTitle, step5aInstruction, true, () => {
                        ChangeState(PrologueState.Step5_Tour_Cauldron);
                    });
                    break;

                case PrologueState.Step5_Tour_Cauldron:
                    EnsureCraftPanelOpenForTutorialStep();
                    // Sorot slot1 & slot2 kuali di kanan
                    Transform s1 = uiBridge != null && uiBridge.craftPanel != null ? uiBridge.craftPanel.transform.Find("Craft/slot1") : null;
                    if (s1 != null) HighlightRectTransform(s1 as RectTransform, new Vector2(180f, 110f));

                    ShowInstructionBox(5, 8, step5bTitle, step5bInstruction, true, () => {
                        ChangeState(PrologueState.Step5_Tour_PHResult);
                    });
                    break;

                case PrologueState.Step5_Tour_PHResult:
                    EnsureCraftPanelOpenForTutorialStep();
                    // Sorot indikator pH & Hasil
                    Transform ph = uiBridge != null && uiBridge.craftPanel != null ? uiBridge.craftPanel.transform.Find("Craft/Hasil") : null;
                    if (ph != null) HighlightRectTransform(ph as RectTransform, new Vector2(160f, 130f));

                    ShowInstructionBox(5, 8, step5cTitle, step5cInstruction, true, () => {
                        ChangeState(PrologueState.Step5_Tour_RecipeDrawer);
                    });
                    break;

                case PrologueState.Step5_Tour_RecipeDrawer:
                    EnsureCraftPanelOpenForTutorialStep();
                    // Buka Laci Resep otomatis
                    if (uiBridge != null && !uiBridge.IsRecipeDrawerOpen)
                    {
                        uiBridge.OpenRecipeDrawer();
                    }

                    // Targetkan referensi langsung RecipeDrawerRoot (fallback cari "Recipe_Drawer" di Craft_panel)
                    Transform drawerWin = (uiBridge != null && uiBridge.RecipeDrawerRoot != null)
                        ? uiBridge.RecipeDrawerRoot.transform
                        : (uiBridge != null && uiBridge.craftPanel != null
                            ? (uiBridge.craftPanel.transform.Find("Recipe_Drawer") ?? uiBridge.craftPanel.transform.Find("Recipe_Drawer_Window"))
                            : null);
                    if (drawerWin != null) HighlightRectTransform(drawerWin as RectTransform);

                    ShowInstructionBox(5, 8, step5dTitle, step5dInstruction, true, () => {
                        // Tutup laci resep
                        if (uiBridge != null) uiBridge.CloseRecipeDrawer();
                        ChangeState(PrologueState.Step6_DragIngredients);
                    });
                    break;

                case PrologueState.Step6_DragIngredients:
                    EnsureCraftPanelOpenForTutorialStep();
                    // Instruksikan drag Basa + Pendingin ke kuali
                    ClearCutoutSpotlight();
                    ShowInstructionBox(6, 8, step6DragTitle, step6DragInstruction, true, () => {
                        if (alchemy != null)
                        {
                            if (!alchemy.slot1Filled && alchemy.ingredientStock != null && alchemy.ingredientStock[0] > 0)
                                alchemy.SetCauldronSlot(0, IngredientType.BahanBasa_Biru);
                            if (!alchemy.slot2Filled && alchemy.ingredientStock != null && alchemy.ingredientStock[1] > 0)
                                alchemy.SetCauldronSlot(1, IngredientType.BahanPendingin_Cyan);
                            alchemy.selectedSlotIndex = 0;
                        }
                        if (uiBridge != null)
                        {
                            uiBridge.RefreshCraftPanel();
                            uiBridge.RefreshUI(true);
                        }
                        ChangeState(PrologueState.Step6_ClickBrew);
                    });

                    if (alchemy != null && alchemy.slot1Filled && alchemy.slot2Filled)
                    {
                        ChangeState(PrologueState.Step6_ClickBrew);
                    }
                    break;

                case PrologueState.Step6_ClickBrew:
                    EnsureCraftPanelOpenForTutorialStep();
                    // Sorot kotak Hasil (pengganti tombol Simpan yang sudah dihapus)
                    if (uiBridge != null && uiBridge.craftResultImage != null)
                    {
                        HighlightRectTransform(uiBridge.craftResultImage.GetComponent<RectTransform>());
                    }
                    ShowInstructionBox(6, 8, step6BrewTitle, step6BrewInstruction, false, null);

                    if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
                    {
                        ExecuteTutorialBrew();
                        break;
                    }

                    // Wajib tunggu pemain meracik hingga masuk ke Hotbar
                    if (alchemy != null && alchemy.GetTotalCount(PotionType.GelSabunBeku) > 0)
                    {
                        ChangeState(PrologueState.Step7_CloseCrafting);
                    }
                    break;

                case PrologueState.Step7_CloseCrafting:
                    // Minta pemain menutup panel Crafting, tunggu benar-benar tertutup.
                    ClearCutoutSpotlight();
                    ShowInstructionBox(7, 8, step7CloseTitle, step7CloseInstruction, false, null);

                    if (uiBridge == null || uiBridge.craftPanel == null || !uiBridge.craftPanel.activeInHierarchy)
                    {
                        ChangeState(PrologueState.Step7_SelectHotbarSlot);
                    }
                    break;

                case PrologueState.Step7_SelectHotbarSlot:
                    if (alchemy == null) alchemy = AlchemyManager.Instance ?? FindObjectOfType<AlchemyManager>();
                    int targetSlot = (alchemy != null) ? alchemy.FindFirstSlotWith(PotionType.GelSabunBeku) : 0;
                    if (targetSlot < 0)
                    {
                        if (alchemy != null)
                        {
                            alchemy.AddPotion(PotionType.GelSabunBeku, 1, true);
                            targetSlot = alchemy.FindFirstSlotWith(PotionType.GelSabunBeku);
                        }
                        if (targetSlot < 0) targetSlot = 0;
                    }

                    // Sorot slot Hotbar tempat Gel Sabun Beku berada
                    if (uiBridge != null && uiBridge.hotbarSlotRoots != null && targetSlot >= 0 && targetSlot < uiBridge.hotbarSlotRoots.Length && uiBridge.hotbarSlotRoots[targetSlot] != null)
                    {
                        HighlightRectTransform(uiBridge.hotbarSlotRoots[targetSlot]);
                    }
                    else if (uiBridge != null && uiBridge.hotbarRoot != null)
                    {
                        HighlightRectTransform(uiBridge.hotbarRoot.GetComponent<RectTransform>());
                    }

                    ShowInstructionBox(7, 8, step7SelectHotbarTitle, step7SelectHotbarInstruction, false, null);

                    // Deteksi jika pemain mengklik slot atau menekan hotkey angkanya (1-6)
                    bool hotkeyPressed = (targetSlot >= 0 && targetSlot < 6) &&
                        (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + targetSlot)) || Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1 + targetSlot)));

                    if (hotkeyPressed && alchemy != null)
                    {
                        alchemy.SelectSlot(targetSlot);
                    }

                    if (_stateTimer > 0.1f && ((alchemy != null && alchemy.selectedSlotIndex == targetSlot) || hotkeyPressed))
                    {
                        ChangeState(PrologueState.Step7_DiscardPotionInfo);
                    }
                    break;

                case PrologueState.Step7_DiscardPotionInfo:
                    // Sorot seluruh Hotbar agar pemain dapat melihat tata letak slot
                    if (uiBridge != null && uiBridge.hotbarRoot != null)
                    {
                        HighlightRectTransform(uiBridge.hotbarRoot.GetComponent<RectTransform>());
                    }
                    else
                    {
                        ClearCutoutSpotlight();
                    }

                    ShowInstructionBox(7, 8, step7DiscardInfoTitle, step7DiscardInfoInstruction, true, () => {
                        ChangeState(PrologueState.Step8_HarvestAllBubbles);
                    });
                    break;

                case PrologueState.Step8_HarvestAllBubbles:
                    // Pastikan simulasi berjalan agar TowerPipeHarvester menerima klik panen bubble (anti-softlock).
                    if (Time.timeScale != 1f)
                        Time.timeScale = 1f;

                    // Gelembung sudah dipicu sekali di ChangeState. Sorot area keempat bubble
                    // (bukan badan menara) & tampilkan penjelasan pipa + instruksi panen.
                    HighlightBubbleArea();
                    ShowInstructionBox(8, 8, step8HarvestTitle, step8HarvestInstruction, false, null);

                    if (harvestPipes != null && harvestPipes.ActiveBubbleCount() == 0 && _stateTimer >= 0.5f)
                    {
                        // Semua bubble dipanen: aktifkan produksi normal & lanjut ke pengenalan Health Bar Menara.
                        harvestPipes.productionEnabled = true;
                        ChangeState(PrologueState.Step9_TowerHealthBar);
                    }
                    break;

                case PrologueState.Step9_TowerHealthBar:
                    if (towerHealthBarCanvasObject != null && !towerHealthBarCanvasObject.activeSelf)
                        towerHealthBarCanvasObject.SetActive(true);

                    HighlightTowerHealthBar();
                    break;

                case PrologueState.Conclusion:
                    ClearCutoutSpotlight();

                    // Tutup Craft_panel
                    if (uiBridge != null)
                    {
                        uiBridge.CloseCraftPanel();
                    }

                    ShowInstructionBox(8, 8, conclusionTitle, conclusionInstruction, true, () => {
                        FinishPrologueTutorial();
                    });
                    break;
            }
        }

        /// <summary>
        /// Langkah lempar ramuan: beri 1 ramuan Basa (Bom Netralisasi) yang efektif vs
        /// Zombie Asam, sorot zombie, buka input lempar, dan tunggu zombie mati.
        /// Bila pemain meleset (stok habis tapi zombie hidup), beri ulang 1 ramuan.
        /// </summary>
        void UpdateScoutZombieStep(float dt)
        {
            if (alchemy == null) alchemy = AlchemyManager.Instance ?? FindObjectOfType<AlchemyManager>();

            // Zombie sudah mati / hancur -> jeda singkat lalu lanjut.
            bool scoutGone = _spawnedScoutZombie == null || _spawnedScoutZombie.IsDead;
            if (scoutGone && !_scoutDead)
            {
                _scoutDead = true;
                _scoutDeathTimer = 0f;
                ClearCutoutSpotlight();
            }

            if (_scoutDead)
            {
                _scoutDeathTimer += dt;
                if (_scoutDeathTimer >= ScoutDeathPause)
                {
                    // Matikan lemparan lagi (fase crafting berikutnya tidak melempar).
                    if (throwTargeting != null)
                    {
                        if (throwTargeting.reticle != null)
                            throwTargeting.reticle.enabled = false;
                        throwTargeting.enabled = false;
                    }

                    ChangeState(PrologueState.Step1_CameraPan);
                }
                return;
            }

            // Sorot zombie yang sedang berjalan.
            if (_spawnedScoutZombie != null)
            {
                HighlightWorldPosition(_spawnedScoutZombie.transform.position + Vector3.up * 0.5f, new Vector2(220f, 200f));
            }

            ShowInstructionBox(1, 8, step1ScoutTitle, step1ScoutInstruction, false, null);

            // Deteksi lemparan (stok 1 -> 0) untuk memulai hitung jeda "meleset".
            int stock = (alchemy != null) ? alchemy.GetTotalCount(PotionType.BomNetralisasi) : 0;

            if (stock <= 0 && _lastScoutPotionStock > 0)
                _scoutMissTimer = 0f;

            if (stock <= 0)
            {
                _scoutMissTimer += dt;
                if (_scoutMissTimer >= ScoutMissReGiveDelay)
                {
                    // Meleset / belum kena: beri ulang 1 ramuan.
                    GiveScoutPotion();
                    _scoutMissTimer = 0f;
                }
            }
            else
            {
                _scoutMissTimer = 0f;
            }

            _lastScoutPotionStock = stock;
        }

        /// <summary>
        /// Kosongkan stok hotbar lalu beri tepat 1 Bom Netralisasi yang efektif
        /// membunuh Zombie Asam, dan equip slot tersebut.
        /// </summary>
        void GiveScoutPotion()
        {
            if (alchemy == null) alchemy = AlchemyManager.Instance ?? FindObjectOfType<AlchemyManager>();
            if (alchemy == null) return;

            alchemy.EnsureHotbarSlots();
            alchemy.ClearAllPotions();

            // Beri Bom Netralisasi (penetral Asam, 2.5x vs Zombie Asam) ke slot pertama yang kosong
            int slot = alchemy.AddPotion(PotionType.BomNetralisasi, 1, true);
            if (slot >= 0)
            {
                alchemy.SelectSlot(slot);
            }

            _lastScoutPotionStock = 1;
            _scoutMissTimer = 0f;
        }

        /// <summary>
        /// Mengeksekusi peracikan ramuan tutorial (Gel Sabun Beku) ke Hotbar
        /// dan memajukan tutorial ke tahap Step7_CloseCrafting.
        /// Dipanggil saat kotak [Hasil] diklik atau tombol konfirmasi ditekan.
        /// </summary>
        public void ExecuteTutorialBrew()
        {
            if (alchemy == null) alchemy = AlchemyManager.Instance ?? FindObjectOfType<AlchemyManager>();
            if (alchemy != null)
            {
                if (!alchemy.slot1Filled || !alchemy.slot2Filled)
                {
                    alchemy.SetCauldronSlot(0, IngredientType.BahanBasa_Biru);
                    alchemy.SetCauldronSlot(1, IngredientType.BahanPendingin_Cyan);
                }

                alchemy.Brew();

                // Pastikan minimal 1 Gel Sabun Beku ada di Hotbar
                if (alchemy.GetTotalCount(PotionType.GelSabunBeku) <= 0)
                {
                    alchemy.AddPotion(PotionType.GelSabunBeku, 1, true);
                }

                int slot = alchemy.FindFirstSlotWith(PotionType.GelSabunBeku);
                if (slot >= 0)
                {
                    alchemy.SelectSlot(slot);
                }
            }

            if (uiBridge != null)
            {
                uiBridge.RefreshCraftPanel();
                uiBridge.RefreshUI(true);
            }

            ChangeState(PrologueState.Step7_CloseCrafting);
        }

        void ChangeState(PrologueState newState)
        {
            CurrentState = newState;
            _stateTimer = 0f;

            if (newState == PrologueState.Intro5_SpawnTutorialZombie)
            {
                SetWizardFacingLeft();
                if (_spawnedScoutZombie == null)
                {
                    SpawnTutorialZombie();
                }
            }

            if (newState == PrologueState.Step1_CameraPan)
            {
                Time.timeScale = 1f;
                if (cameraRig == null) cameraRig = FindObjectOfType<Arena25DCameraRig>();
                if (cameraRig != null)
                {
                    cameraRig.enabled = true;
                }
                if (wizard == null) wizard = GameObject.Find("Wizard");
                if (wizard != null)
                {
                    var wc = wizard.GetComponent<WizardController>();
                    if (wc == null) wc = wizard.AddComponent<WizardController>();
                    wc.enabled = true;
                    wc.enableInput = true;
                    _wizardStartX = wizard.transform.position.x;
                }
                _isCamMoving = false;
                _playerMovedWizardLeft = false;
                _playerMovedWizardRight = false;
                _hasMovedInStep = false;
                _moveStepTimer = 0f;
            }

            if (newState == PrologueState.Step1_ScoutZombie)
            {
                // Buka input lempar ramuan ke arena.
                if (throwTargeting != null)
                    throwTargeting.enabled = true;

                // Tahan/perlambat zombie agar tidak sampai menara sebelum terkena lemparan.
                if (_zombiePathFollower != null)
                    _zombiePathFollower.moveSpeed = 0.06f;
                if (_spawnedScoutZombie != null)
                    _spawnedScoutZombie.gameObject.SetActive(true);

                // Reset tracking & beri tepat 1 ramuan efektif.
                _scoutDead = false;
                _scoutDeathTimer = 0f;
                _scoutMissTimer = 0f;
                GiveScoutPotion();
            }

            if (newState == PrologueState.Step6_ClickBrew)
            {
                if (alchemy == null) alchemy = AlchemyManager.Instance ?? FindObjectOfType<AlchemyManager>();
                if (alchemy != null)
                {
                    if (!alchemy.slot1Filled || !alchemy.slot2Filled)
                    {
                        alchemy.SetCauldronSlot(0, IngredientType.BahanBasa_Biru);
                        alchemy.SetCauldronSlot(1, IngredientType.BahanPendingin_Cyan);
                    }
                    alchemy.selectedSlotIndex = 0;
                }
                if (uiBridge != null)
                {
                    uiBridge.RefreshCraftPanel();
                    uiBridge.RefreshUI(true);
                }
            }

            if (newState == PrologueState.Step7_SelectHotbarSlot)
            {
                if (alchemy == null) alchemy = AlchemyManager.Instance ?? FindObjectOfType<AlchemyManager>();
                if (alchemy != null)
                {
                    alchemy.EnsureHotbarSlots();
                    int targetSlot = alchemy.FindFirstSlotWith(PotionType.GelSabunBeku);
                    if (targetSlot < 0)
                    {
                        alchemy.AddPotion(PotionType.GelSabunBeku, 1, true);
                        targetSlot = alchemy.FindFirstSlotWith(PotionType.GelSabunBeku);
                    }

                    // Jika slot target saat ini sedang aktif terpilih, alihkan ke slot lain
                    // agar pemain harus berinteraksi (mengklik / menekan angka) untuk memilihnya
                    if (targetSlot >= 0 && alchemy.selectedSlotIndex == targetSlot)
                    {
                        int otherSlot = (targetSlot + 1) % 6;
                        alchemy.SelectSlot(otherSlot);
                    }
                }
                if (uiBridge != null)
                {
                    uiBridge.RefreshUI(true);
                }
            }

            if (newState == PrologueState.Step8_HarvestAllBubbles)
            {
                // Pastikan timeScale = 1f agar TowerPipeHarvester aktif memproses klik bubble (anti-softlock).
                Time.timeScale = 1f;

                // Munculkan keempat bubble panen menara sekaligus (sekali saja saat masuk tahap).
                if (harvestPipes != null)
                {
                    harvestPipes.gameObject.SetActive(true);
                    harvestPipes.ForceSpawnAllBubbles();
                }
            }

            if (newState == PrologueState.Step9_TowerHealthBar)
            {
                Time.timeScale = 1f;
                ResolveTowerHealthBarReferences();

                if (towerHealthBarCanvasObject != null)
                    towerHealthBarCanvasObject.SetActive(true);

                if (TowerHealthManager.Instance != null)
                    TowerHealthManager.Instance.SyncHealthBarUI();

                HighlightTowerHealthBar();
                ShowInstructionBox(9, 9, step9TowerHealthTitle, step9TowerHealthInstruction, true, FinishPrologueTutorial);
            }
        }

        void HighlightTowerHealthBar()
        {
            ResolveTowerHealthBarReferences();
            if (towerHealthBarTarget != null)
            {
                float pad = 24f * GetDynamicScreenScale();
                HighlightRectTransform(towerHealthBarTarget, new Vector2(pad, pad * 0.8f));
            }
            else if (towerHealthBarCanvasObject != null)
            {
                HighlightWorldPosition(towerHealthBarCanvasObject.transform.position, new Vector2(360f, 90f));
            }
            else
            {
                HighlightWorldPosition(GetBalconyWorldPos() + Vector3.up * 1.1f, new Vector2(360f, 90f));
            }
        }

        // ------------------------------------------------------------------
        // Cutscene & Kamera Animasi (Lerp Tanpa Coroutine & Clamped ke BG_Arena)
        // ------------------------------------------------------------------

        public SpriteRenderer GetArenaBackgroundRenderer()
        {
            if (arenaBackgroundRenderer != null) return arenaBackgroundRenderer;

            GameObject bg = GameObject.Find("BG_Arena");
            if (bg != null)
            {
                SpriteRenderer sr = bg.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    arenaBackgroundRenderer = sr;
                    return sr;
                }
            }

            GameObject arenaGo = GameObject.Find("Arena_25D");
            if (arenaGo != null)
            {
                Transform env = arenaGo.transform.Find("Environment_Layers");
                if (env != null)
                {
                    Transform bgT = env.Find("BG_Arena");
                    if (bgT != null)
                    {
                        SpriteRenderer sr = bgT.GetComponent<SpriteRenderer>();
                        if (sr != null)
                        {
                            arenaBackgroundRenderer = sr;
                            return sr;
                        }
                    }
                }
            }

            SpriteRenderer[] allSrs = FindObjectsOfType<SpriteRenderer>(true);
            for (int i = 0; i < allSrs.Length; i++)
            {
                if (allSrs[i].gameObject.name.Equals("BG_Arena", StringComparison.OrdinalIgnoreCase))
                {
                    arenaBackgroundRenderer = allSrs[i];
                    return arenaBackgroundRenderer;
                }
            }

            return null;
        }

        Vector3 GetArenaCenterWorldPos()
        {
            SpriteRenderer bg = GetArenaBackgroundRenderer();
            if (bg != null)
            {
                Vector3 c = bg.bounds.center;
                return new Vector3(c.x, c.y, FixedCameraZ);
            }
            return new Vector3(0f, 0f, FixedCameraZ);
        }

        public float ClampCameraZoom(float requestedSize)
        {
            if (mainCamera == null) mainCamera = Camera.main;
            float aspect = (mainCamera != null && mainCamera.aspect > 0.01f) ? mainCamera.aspect : (16f / 9f);

            float minSize = 1.5f;
            float maxSize = 4.79f;

            SpriteRenderer bg = GetArenaBackgroundRenderer();
            if (bg != null)
            {
                Bounds b = bg.bounds;
                if (b.size.x > 1f && b.size.y > 1f)
                {
                    float maxAllowed = Mathf.Min(b.extents.y, b.extents.x / aspect);
                    maxSize = Mathf.Max(minSize, maxAllowed);
                }
            }

            return Mathf.Clamp(requestedSize, minSize, maxSize);
        }

        public Vector3 ClampCameraPositionToBounds(Vector3 targetPos, float orthoSize)
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return new Vector3(targetPos.x, targetPos.y, FixedCameraZ);

            SpriteRenderer bg = GetArenaBackgroundRenderer();
            if (bg == null)
            {
                return new Vector3(targetPos.x, targetPos.y, FixedCameraZ);
            }

            Bounds b = bg.bounds;
            if (b.size.x < 1f || b.size.y < 1f)
            {
                return new Vector3(targetPos.x, targetPos.y, FixedCameraZ);
            }

            float aspect = (mainCamera.aspect > 0.01f) ? mainCamera.aspect : (16f / 9f);
            float halfHeight = orthoSize;
            float halfWidth = halfHeight * aspect;

            float minCamX = b.min.x + halfWidth;
            float maxCamX = b.max.x - halfWidth;
            float clampedX;
            if (minCamX >= maxCamX)
                clampedX = b.center.x;
            else
                clampedX = Mathf.Clamp(targetPos.x, minCamX, maxCamX);

            float minCamY = b.min.y + halfHeight;
            float maxCamY = b.max.y - halfHeight;
            float clampedY;
            if (minCamY >= maxCamY)
                clampedY = b.center.y;
            else
                clampedY = Mathf.Clamp(targetPos.y, minCamY, maxCamY);

            return new Vector3(clampedX, clampedY, FixedCameraZ);
        }

        public void ApplyCameraBoundsConstraint()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return;

            float clampedSize = ClampCameraZoom(mainCamera.orthographicSize);
            if (Mathf.Abs(mainCamera.orthographicSize - clampedSize) > 0.001f)
            {
                mainCamera.orthographicSize = clampedSize;
            }

            // Clamp posisi kamera (x, y) agar view frustum tidak pernah keluar dari BG_Arena
            Vector3 camPos = mainCamera.transform.position;
            Vector3 clampedPos = ClampCameraPositionToBounds(camPos, mainCamera.orthographicSize);
            clampedPos.z = FixedCameraZ;
            mainCamera.transform.position = clampedPos;
        }

        void StartCameraTransition(Vector3 targetPos, float targetSize, float duration)
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return;

            if (cameraRig != null)
            {
                cameraRig.enabled = false;
            }

            float safeTargetSize = ClampCameraZoom(targetSize);
            Vector3 safeTargetPos = ClampCameraPositionToBounds(targetPos, safeTargetSize);

            Vector3 currentPos = mainCamera.transform.position;
            currentPos.z = FixedCameraZ;
            mainCamera.transform.position = currentPos;

            float baseDuration = cameraTransitionDuration > 0f ? cameraTransitionDuration : 1.2f;
            float safeDuration = duration > 0f ? Mathf.Max(baseDuration, duration) : baseDuration;

            _camStartPos = currentPos;
            _camTargetPos = safeTargetPos;
            _camStartSize = ClampCameraZoom(mainCamera.orthographicSize);
            _camTargetSize = safeTargetSize;
            _camTransitionDuration = Mathf.Max(0.1f, safeDuration);
            _camTransitionElapsed = 0f;
            _camFollowVelocity = Vector3.zero;
            _isCamMoving = true;
        }

        void ApplyPrologueCameraInLateUpdate(float unscaledDt)
        {
            if (mainCamera == null) return;

            if (_isCamMoving)
            {
                _camTransitionElapsed += unscaledDt;
                float normalizedTime = Mathf.Clamp01(_camTransitionElapsed / Mathf.Max(0.1f, _camTransitionDuration));
                float eased = Mathf.SmoothStep(0f, 1f, normalizedTime);

                float nextSize = ClampCameraZoom(Mathf.Lerp(_camStartSize, _camTargetSize, eased));
                Vector3 rawNextPos = Vector3.Lerp(_camStartPos, _camTargetPos, eased);
                Vector3 nextPos = ClampCameraPositionToBounds(rawNextPos, nextSize);
                nextPos.z = FixedCameraZ;

                mainCamera.orthographicSize = nextSize;
                mainCamera.transform.position = nextPos;

                if (normalizedTime >= 1f)
                {
                    Vector3 finalPos = ClampCameraPositionToBounds(_camTargetPos, _camTargetSize);
                    finalPos.z = FixedCameraZ;
                    mainCamera.orthographicSize = _camTargetSize;
                    mainCamera.transform.position = finalPos;
                    _isCamMoving = false;
                }
                return;
            }

            if (CurrentState == PrologueState.Intro6_CameraZoomInZombie && _spawnedScoutZombie != null)
            {
                Vector3 currentPos = mainCamera.transform.position;
                currentPos.z = FixedCameraZ;
                float smoothTime = 1f / Mathf.Max(1f, cameraTransitionSpeed);
                Vector3 followPos = Vector3.SmoothDamp(currentPos, _camTargetPos, ref _camFollowVelocity, smoothTime, Mathf.Infinity, unscaledDt);
                followPos = ClampCameraPositionToBounds(followPos, mainCamera.orthographicSize);
                followPos.z = FixedCameraZ;
                mainCamera.transform.position = followPos;
            }
        }

        Transform GetWizardTransform()
        {
            if (wizardTransform != null) return wizardTransform;
            if (wizard == null) wizard = GameObject.Find("Wizard");
            if (wizard != null)
            {
                wizardTransform = wizard.transform;
                return wizardTransform;
            }
            return null;
        }

        Vector3 GetBalconyWorldPos()
        {
            Transform wt = GetWizardTransform();
            if (wt != null) return wt.position;
            if (marie != null) return marie.transform.position;
            GameObject b = GameObject.Find("Tower_Balcony");
            if (b != null) return b.transform.position;
            return Vector3.zero;
        }

        void SpawnTutorialZombie()
        {
            if (tutorialZombiePrefab == null || waveManager == null) return;

            Transform spawnPath = waveManager.leftPath != null ? waveManager.leftPath : waveManager.rightPath;
            if (spawnPath == null) return;

            Vector3 spawnPos = spawnPath.childCount > 0 ? spawnPath.GetChild(0).position : Vector3.left * 8f;

            _spawnedScoutZombie = Instantiate(tutorialZombiePrefab, spawnPos, Quaternion.identity);
            _spawnedScoutZombie.name = "Tutorial_Scout_Zombie";

            // HP rendah agar 1 lemparan ramuan Basa (Bom Netralisasi) langsung membunuhnya.
            _spawnedScoutZombie.SetInitialHealth(30);

            _zombiePathFollower = _spawnedScoutZombie.GetComponent<PathFollower25D>();
            if (_zombiePathFollower != null)
            {
                List<Transform> pts = new List<Transform>();
                for (int i = 0; i < spawnPath.childCount; i++) pts.Add(spawnPath.GetChild(i));
                _zombiePathFollower.waypoints = pts.ToArray();
                _zombiePathFollower.moveSpeed = tutorialZombieMoveSpeed;
            }
        }

        // ------------------------------------------------------------------
        // Cutout Spotlight (4 Dimmer Panels)
        // ------------------------------------------------------------------

        public void HighlightRectTransform(RectTransform targetRt, Vector2? customPadding = null)
        {
            _currentSpotlightTarget = targetRt;
            _currentSpotlightPadding = customPadding ?? new Vector2(16f, 16f);
            _spotlightActive = true;

            if (_spotlightFrameRt != null)
                _spotlightFrameRt.gameObject.SetActive(true);

            UpdateCutoutDimmer(_currentSpotlightPadding);
        }

        static float GetDynamicScreenScale()
        {
            return Mathf.Max(0.25f, Screen.height / 1080f);
        }

        public void HighlightWorldPosition(Vector3 worldPos, Vector2 screenBoxSize)
        {
            _currentSpotlightTarget = null;
            _spotlightActive = true;

            if (_spotlightFrameRt != null)
                _spotlightFrameRt.gameObject.SetActive(true);

            // Skalakan ukuran kotak spotlight secara dinamis berdasarkan tinggi layar aktual (tanpa caching statis).
            Vector2 scaledBox = screenBoxSize * GetDynamicScreenScale();
            Vector2 screenPoint = mainCamera != null ? (Vector2)mainCamera.WorldToScreenPoint(worldPos) : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            ApplyCutoutRect(new Rect(screenPoint.x - scaledBox.x * 0.5f, screenPoint.y - scaledBox.y * 0.5f, scaledBox.x, scaledBox.y));
        }

        /// <summary>
        /// Sorot area yang mencakup keempat gelembung panen di atas menara (menghitung
        /// bounding box dari posisi bubble), bukan badan menara. Bila bubble belum
        /// tersedia, fallback ke area pipa menara.
        /// </summary>
        public void HighlightBubbleArea()
        {
            if (mainCamera == null) mainCamera = Camera.main;

            bool any = false;
            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;

            if (harvestPipes != null && harvestPipes.pipes != null)
            {
                for (int i = 0; i < harvestPipes.pipes.Count; i++)
                {
                    TowerPipeHarvester.HarvestPipe pipe = harvestPipes.pipes[i];
                    if (pipe == null || pipe.bubbleTransform == null) continue;

                    Vector3 sp = mainCamera != null ? (Vector3)mainCamera.WorldToScreenPoint(pipe.bubbleTransform.position) : pipe.bubbleTransform.position;
                    minX = Mathf.Min(minX, sp.x); maxX = Mathf.Max(maxX, sp.x);
                    minY = Mathf.Min(minY, sp.y); maxY = Mathf.Max(maxY, sp.y);
                    any = true;
                }
            }

            if (!any)
            {
                // Fallback: area pipa menara.
                HighlightWorldPosition(GetBalconyWorldPos() + new Vector3(0f, -0.2f, 0f), new Vector2(280f, 220f));
                return;
            }

            // Skala padding dinamis mengikuti Screen.height / 1080f agar presisi di 540p, 1080p, maupun 4K Fullscreen.
            float pad = 70f * GetDynamicScreenScale();
            Rect rect = new Rect(minX - pad, minY - pad, (maxX - minX) + pad * 2f, (maxY - minY) + pad * 2f);

            _currentSpotlightTarget = null;
            _spotlightActive = true;
            if (_spotlightFrameRt != null)
                _spotlightFrameRt.gameObject.SetActive(true);
            ApplyCutoutRect(rect);
        }

        public void SetDimmerAlpha(float alpha)
        {
            float safeAlpha = Mathf.Clamp(alpha, 0f, 0.45f);
            Color c = new Color(dimmerColor.r, dimmerColor.g, dimmerColor.b, safeAlpha);
            if (_dimmerTop != null) { Image img = _dimmerTop.GetComponent<Image>(); if (img != null) img.color = c; }
            if (_dimmerBottom != null) { Image img = _dimmerBottom.GetComponent<Image>(); if (img != null) img.color = c; }
            if (_dimmerLeft != null) { Image img = _dimmerLeft.GetComponent<Image>(); if (img != null) img.color = c; }
            if (_dimmerRight != null) { Image img = _dimmerRight.GetComponent<Image>(); if (img != null) img.color = c; }
            if (_dimmerFull != null) { Image img = _dimmerFull.GetComponent<Image>(); if (img != null) img.color = c; }
        }

        public static string SanitizeTutorialText(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace("⁻", "<size=70%><sup>-</sup></size>")
                       .Replace("\u207B", "<size=70%><sup>-</sup></size>")
                       .Replace("⁺", "<size=70%><sup>+</sup></size>")
                       .Replace("\u207A", "<size=70%><sup>+</sup></size>")
                       .Replace("—", " - ")
                       .Replace("–", "-")
                       .Replace("✦", "")
                       .Replace("✧", "");
        }

        public void ClearCutoutSpotlight()
        {
            _spotlightActive = false;
            _currentSpotlightTarget = null;

            if (_spotlightFrameRt != null)
                _spotlightFrameRt.gameObject.SetActive(false);

            SetDimmerAlpha(0f);

            // Tutup cutout: nonaktifkan seluruh panel dimmer
            if (_dimmerFull != null) _dimmerFull.gameObject.SetActive(false);
            if (_dimmerTop != null) _dimmerTop.gameObject.SetActive(false);
            if (_dimmerBottom != null) _dimmerBottom.gameObject.SetActive(false);
            if (_dimmerLeft != null) _dimmerLeft.gameObject.SetActive(false);
            if (_dimmerRight != null) _dimmerRight.gameObject.SetActive(false);
        }

        void UpdateCutoutDimmer(Vector2 padding)
        {
            if (_currentSpotlightTarget == null)
            {
                ClearCutoutSpotlight();
                return;
            }

            Vector3[] corners = new Vector3[4];
            _currentSpotlightTarget.GetWorldCorners(corners);

            Canvas targetCanvas = _currentSpotlightTarget.GetComponentInParent<Canvas>();
            Camera targetCam = (targetCanvas != null && targetCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? (targetCanvas.worldCamera != null ? targetCanvas.worldCamera : mainCamera)
                : null;

            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;

            for (int i = 0; i < 4; i++)
            {
                Vector2 sp = targetCam != null
                    ? RectTransformUtility.WorldToScreenPoint(targetCam, corners[i])
                    : (Vector2)corners[i];
                if (sp.x < minX) minX = sp.x;
                if (sp.x > maxX) maxX = sp.x;
                if (sp.y < minY) minY = sp.y;
                if (sp.y > maxY) maxY = sp.y;
            }

            Rect screenRect = new Rect(
                minX - padding.x,
                minY - padding.y,
                (maxX - minX) + padding.x * 2f,
                (maxY - minY) + padding.y * 2f);
            ApplyCutoutRect(screenRect);
        }

        void ApplyCutoutRect(Rect holeRect)
        {
            if (_canvasRt == null) return;

            _lastScreenWidth = Screen.width;
            _lastScreenHeight = Screen.height;

            float screenW = Mathf.Max(1f, Screen.width);
            float screenH = Mathf.Max(1f, Screen.height);

            // Pastikan alpha dimmer lembut (maksimal 0.45f) saat spotlight aktif
            SetDimmerAlpha(Mathf.Min(spotlightDimmerAlpha, 0.45f));

            if (_dimmerFull != null) _dimmerFull.gameObject.SetActive(false);
            if (_dimmerTop != null) _dimmerTop.gameObject.SetActive(true);
            if (_dimmerBottom != null) _dimmerBottom.gameObject.SetActive(true);
            if (_dimmerLeft != null) _dimmerLeft.gameObject.SetActive(true);
            if (_dimmerRight != null) _dimmerRight.gameObject.SetActive(true);

            // Konversi holeRect ke normalized anchor [0..1] relatif terhadap _canvasRt
            float xMin, xMax, yMin, yMax;
            if (_tutorialCanvas != null && _tutorialCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                Camera canvasCam = _tutorialCanvas.worldCamera != null ? _tutorialCanvas.worldCamera : mainCamera;
                Rect canvasRect = _canvasRt.rect;
                Vector2 localMin, localMax;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRt, holeRect.min, canvasCam, out localMin);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRt, holeRect.max, canvasCam, out localMax);

                float cw = Mathf.Max(1f, canvasRect.width);
                float ch = Mathf.Max(1f, canvasRect.height);
                xMin = Mathf.Clamp01((localMin.x - canvasRect.xMin) / cw);
                xMax = Mathf.Clamp01((localMax.x - canvasRect.xMin) / cw);
                yMin = Mathf.Clamp01((localMin.y - canvasRect.yMin) / ch);
                yMax = Mathf.Clamp01((localMax.y - canvasRect.yMin) / ch);
            }
            else
            {
                xMin = Mathf.Clamp01(holeRect.xMin / screenW);
                xMax = Mathf.Clamp01(holeRect.xMax / screenW);
                yMin = Mathf.Clamp01(holeRect.yMin / screenH);
                yMax = Mathf.Clamp01(holeRect.yMax / screenH);
            }

            if (xMax < xMin) xMax = xMin;
            if (yMax < yMin) yMax = yMin;

            // Dimmer Top: y [yMax, 1], x [0, 1]
            SetDimmerNormalizedRect(_dimmerTop, 0f, yMax, 1f, 1f);
            // Dimmer Bottom: y [0, yMin], x [0, 1]
            SetDimmerNormalizedRect(_dimmerBottom, 0f, 0f, 1f, yMin);
            // Dimmer Left: y [yMin, yMax], x [0, xMin]
            SetDimmerNormalizedRect(_dimmerLeft, 0f, yMin, xMin, yMax);
            // Dimmer Right: y [yMin, yMax], x [xMax, 1]
            SetDimmerNormalizedRect(_dimmerRight, xMax, yMin, 1f, yMax);

            // Posisi Frame Spotlight Emas menggunakan normalized anchor yang sama
            if (_spotlightFrameRt != null)
            {
                _spotlightFrameRt.pivot = new Vector2(0.5f, 0.5f);
                SetDimmerNormalizedRect(_spotlightFrameRt, xMin, yMin, xMax, yMax);
            }
        }

        static void SetDimmerNormalizedRect(RectTransform rt, float xMin, float yMin, float xMax, float yMax)
        {
            if (rt == null) return;

            rt.anchorMin = new Vector2(xMin, yMin);
            rt.anchorMax = new Vector2(xMax, yMax);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        void HandleSpotlightPulse(float dt)
        {
            if (!_spotlightActive || _spotlightFrameRt == null) return;

            _spotlightPulseTimer += dt * 3.5f;
            float pulse = 1f + Mathf.Sin(_spotlightPulseTimer) * 0.03f;
            _spotlightFrameRt.localScale = Vector3.one * pulse;

            float alpha = 0.85f + Mathf.Sin(_spotlightPulseTimer) * 0.15f;
            Color gold = new Color(1f, 0.835f, 0.31f, alpha);
            if (_spotlightBorders != null)
            {
                for (int i = 0; i < _spotlightBorders.Length; i++)
                {
                    if (_spotlightBorders[i] != null)
                        _spotlightBorders[i].color = gold;
                }
            }
        }

        // ------------------------------------------------------------------
        // Speech Bubble & Instruction Box UI
        // ------------------------------------------------------------------

        void StartAutomaticSpeechBubble()
        {
            ClearCutoutSpotlight();

            if (_speechBubbleRoot != null)
            {
                _speechBubbleRoot.SetActive(true);
            }

            if (_speechBubbleCg != null)
            {
                _speechBubbleCg.alpha = 1f;
            }

            if (speechSentences == null || speechSentences.Length == 0)
            {
                speechSentences = new string[0];
            }

            _currentSentenceIndex = 0;
            _currentCharIndex = 0;
            _typewriterTimer = 0f;
            _sentencePauseTimer = 0f;
            _isSentenceComplete = false;
            _isFadingOutBubble = false;
            _bubbleFadeAlpha = 1f;

            if (_speechBubbleBodyText != null)
            {
                _speechBubbleBodyText.text = "";
            }

            UpdateSpeechBubblePosition();
        }

        void UpdateAutomaticSpeechBubble(float dt)
        {
            if (_isFadingOutBubble)
            {
                _bubbleFadeAlpha -= dt * 2.5f;
                if (_speechBubbleCg != null)
                {
                    _speechBubbleCg.alpha = Mathf.Clamp01(_bubbleFadeAlpha);
                }

                if (_bubbleFadeAlpha <= 0f)
                {
                    if (_speechBubbleRoot != null)
                        _speechBubbleRoot.SetActive(false);

                    // Balon dialog selesai, pertahankan kamera di framing arena penuh & lanjut ke tutorial membunuh zombie
                    float gameplaySize = ClampCameraZoom(defaultCameraSize > 0f ? defaultCameraSize : overviewOrthoSize);
                    Vector3 arenaTarget = ClampCameraPositionToBounds(GetArenaCenterWorldPos(), gameplaySize);
                    if (mainCamera != null &&
                        (Mathf.Abs(mainCamera.orthographicSize - gameplaySize) > 0.02f ||
                         Vector2.Distance(mainCamera.transform.position, arenaTarget) > 0.02f))
                    {
                        StartCameraTransition(arenaTarget, gameplaySize, cameraTransitionDuration);
                    }
                    if (_skipButtonRoot != null)
                        _skipButtonRoot.SetActive(true);
                    ChangeState(PrologueState.Step1_ScoutZombie);
                }
                return;
            }

            if (speechSentences == null || _currentSentenceIndex >= speechSentences.Length)
            {
                _isFadingOutBubble = true;
                return;
            }

            string currentSentence = speechSentences[_currentSentenceIndex];

            if (!_isSentenceComplete)
            {
                _typewriterTimer += dt;
                const float charInterval = 0.025f; // Kecepatan efek typewriter

                while (_typewriterTimer >= charInterval && _currentCharIndex < currentSentence.Length)
                {
                    _typewriterTimer -= charInterval;
                    _currentCharIndex++;
                    if (_speechBubbleBodyText != null)
                    {
                        _speechBubbleBodyText.text = currentSentence.Substring(0, _currentCharIndex);
                    }
                }

                if (_currentCharIndex >= currentSentence.Length)
                {
                    _isSentenceComplete = true;
                    _sentencePauseTimer = 0f;
                }
            }
            else
            {
                _sentencePauseTimer += dt;
                // Jeda baca otomatis: ~2.2 detik per kalimat (tanpa perlu klik tombol)
                if (_sentencePauseTimer >= 2.2f)
                {
                    _currentSentenceIndex++;
                    if (_currentSentenceIndex < speechSentences.Length)
                    {
                        _currentCharIndex = 0;
                        _isSentenceComplete = false;
                        _typewriterTimer = 0f;
                        _sentencePauseTimer = 0f;
                        if (_speechBubbleBodyText != null)
                        {
                            _speechBubbleBodyText.text = "";
                        }
                    }
                    else
                    {
                        // Kalimat terakhir selesai, balon dialog fade-out otomatis
                        _isFadingOutBubble = true;
                        _bubbleFadeAlpha = 1f;
                    }
                }
            }
        }

        void ShowMarieSpeechBubble(string text, Action onContinue)
        {
            ClearCutoutSpotlight();

            if (_speechBubbleRoot != null)
            {
                _speechBubbleRoot.SetActive(true);
            }

            if (_speechBubbleCg != null)
            {
                _speechBubbleCg.alpha = 1f;
            }

            if (_speechBubbleBodyText != null)
            {
                _speechBubbleBodyText.text = SanitizeTutorialText(text);
            }

            UpdateSpeechBubblePosition();
        }

        void SetWizardAlpha(float alpha)
        {
            Transform wt = GetWizardTransform();
            if (wt == null) return;

            float clamped = Mathf.Clamp01(alpha);
            SpriteRenderer[] renderers = wt.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    Color c = renderers[i].color;
                    c.a = clamped;
                    renderers[i].color = c;
                }
            }

            CanvasGroup[] canvasGroups = wt.GetComponentsInChildren<CanvasGroup>(true);
            for (int i = 0; i < canvasGroups.Length; i++)
            {
                if (canvasGroups[i] != null)
                    canvasGroups[i].alpha = clamped;
            }
        }

        void SetWizardFacingLeft()
        {
            Transform wt = GetWizardTransform();
            if (wt == null) return;

            Vector3 s = wt.localScale;
            float absX = Mathf.Abs(s.x);
            if (absX < 0.0001f) absX = 1f;
            s.x = wizardFaceLeftFlipX ? -absX : absX;
            wt.localScale = s;
        }

        void SetWizardWalkAnimation(bool isWalking)
        {
            Transform wt = GetWizardTransform();
            if (wt == null) return;

            Animator anim = wt.GetComponent<Animator>() ?? wt.GetComponentInChildren<Animator>(true);
            if (anim == null || anim.runtimeAnimatorController == null) return;

            for (int i = 0; i < anim.parameterCount; i++)
            {
                AnimatorControllerParameter param = anim.GetParameter(i);
                if (param.type == AnimatorControllerParameterType.Bool)
                {
                    if (param.name == "isRun" || param.name == "isWalking")
                        anim.SetBool(param.name, isWalking);
                    else if (!isWalking && (param.name == "isLookUp" || param.name == "isJump"))
                        anim.SetBool(param.name, false);
                }
                else if (param.type == AnimatorControllerParameterType.Float && param.name == "Speed")
                {
                    anim.SetFloat(param.name, isWalking ? 1f : 0f);
                }
            }
        }

        public void HideMariePlaceholder()
        {
            if (marie != null)
            {
                if (marie.spriteRenderer != null)
                {
                    marie.spriteRenderer.enabled = false;
                    Color c = marie.spriteRenderer.color;
                    c.a = 0f;
                    marie.spriteRenderer.color = c;
                }

                SpriteRenderer[] childRenderers = marie.GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < childRenderers.Length; i++)
                {
                    if (childRenderers[i] != null)
                    {
                        childRenderers[i].enabled = false;
                        Color c = childRenderers[i].color;
                        c.a = 0f;
                        childRenderers[i].color = c;
                    }
                }

                marie.gameObject.SetActive(false);
            }

            string[] candidateNames = new string[]
            {
                "marieRenderer",
                "mariePlaceholder",
                "MarieCurie_Placeholder",
                "Marie_Placeholder",
                "MariePlaceholder",
                "MarieCurie",
                "Marie_Curie",
                "Placeholder_Marie",
                "Marie"
            };

            for (int i = 0; i < candidateNames.Length; i++)
            {
                GameObject obj = GameObject.Find(candidateNames[i]);
                if (obj != null && (wizard == null || (obj != wizard && !obj.transform.IsChildOf(wizard.transform))))
                {
                    var r = obj.GetComponent<Renderer>();
                    if (r != null) r.enabled = false;
                    obj.SetActive(false);
                }
            }

            GameObject arena = GameObject.Find("Arena_25D");
            if (arena != null)
            {
                Transform[] transforms = arena.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    Transform t = transforms[i];
                    if (t == null) continue;
                    if (wizard != null && (t.gameObject == wizard || t.IsChildOf(wizard.transform)))
                        continue;

                    string lower = t.name.ToLowerInvariant();
                    if (lower.Contains("marie") || lower.Contains("placeholder"))
                    {
                        var r = t.GetComponent<Renderer>();
                        if (r != null) r.enabled = false;
                        t.gameObject.SetActive(false);
                    }
                }
            }
        }

        void UpdateSpeechBubblePosition()
        {
            if (_speechBubbleRt == null || _canvasRt == null || mainCamera == null) return;

            if (wizard == null) wizard = GameObject.Find("Wizard");
            if (wizard == null) return;

            // Pastikan acuan posisi speech bubble hanya memakai objek Wizard (+1.2f world unit dari pusat Wizard)
            Vector3 worldPos = wizard.transform.position + Vector3.up * 1.2f;
            Camera canvasCam = (_tutorialCanvas != null && _tutorialCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? (_tutorialCanvas.worldCamera != null ? _tutorialCanvas.worldCamera : mainCamera)
                : null;

            Vector2 localPoint;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRt, mainCamera.WorldToScreenPoint(worldPos), canvasCam, out localPoint))
            {
                // Clamp dalam koordinat lokal Canvas (relatif terhadap pivot Canvas), lalu kompensasikan
                // offset anchor Marie_SpeechBubble (mis. anchor (0.5, 0.15)) tanpa mengubah anchor Inspector.
                Rect canvasRect = _canvasRt.rect;
                float halfW = _speechBubbleRt.rect.width * 0.5f;
                float halfH = _speechBubbleRt.rect.height * 0.5f;

                float minX = canvasRect.xMin + halfW + 20f;
                float maxX = canvasRect.xMax - halfW - 20f;
                float minY = canvasRect.yMin + halfH + 20f;
                float maxY = canvasRect.yMax - halfH - 20f;

                float clampedX = (minX <= maxX) ? Mathf.Clamp(localPoint.x, minX, maxX) : canvasRect.center.x;
                float clampedY = (minY <= maxY) ? Mathf.Clamp(localPoint.y, minY, maxY) : canvasRect.center.y;

                Vector2 anchorCenter = (_speechBubbleRt.anchorMin + _speechBubbleRt.anchorMax) * 0.5f;
                Vector2 anchorOffset = new Vector2(
                    (anchorCenter.x - _canvasRt.pivot.x) * canvasRect.width,
                    (anchorCenter.y - _canvasRt.pivot.y) * canvasRect.height);

                _speechBubbleRt.anchoredPosition = new Vector2(clampedX, clampedY) - anchorOffset;
            }
        }

        void ShowInstructionBox(int stepNum, int totalSteps, string title, string instruction, bool showContinueBtn, Action onContinue)
        {
            if (_instructionBoxRoot != null)
                _instructionBoxRoot.SetActive(true);

            if (_instructionStepBadge != null)
            {
                _instructionStepBadge.text = string.Format(stepBadgeFormat, stepNum, totalSteps);
            }

            if (_instructionTitleText != null)
            {
                _instructionTitleText.text = SanitizeTutorialText(title);
            }

            if (_instructionBodyText != null)
            {
                _instructionBodyText.text = SanitizeTutorialText(instruction);
            }

            if (_instructionContinueButton != null)
            {
                _instructionContinueButton.gameObject.SetActive(showContinueBtn);
                if (showContinueBtn)
                {
                    _instructionContinueButton.onClick.RemoveAllListeners();
                    _instructionContinueButton.onClick.AddListener(() => {
                        onContinue?.Invoke();
                    });
                }
            }
        }

        // ------------------------------------------------------------------
        // Input Global & Skip
        // ------------------------------------------------------------------

        void HandleGlobalInput()
        {
            // Jangan izinkan shortcut Skip saat Craft_panel sedang terbuka (hindari bentrok dengan penutupan panel).
            bool craftOpen = uiBridge != null && uiBridge.craftPanel != null && uiBridge.craftPanel.activeInHierarchy;

            if (CurrentState != PrologueState.Intro1_FadeOutScreen && !craftOpen)
            {
#if UNITY_WEBGL
                // Di WebGL Fullscreen, Escape dipakai browser untuk keluar Fullscreen.
                // Gunakan tombol Skip_Button di UI atau shortcut Backspace agar tidak bentrok.
                bool skipPressed = Input.GetKeyDown(KeyCode.Backspace);
#else
                bool skipPressed = Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace);
#endif
                if (skipPressed)
                {
                    SkipTutorial();
                    return;
                }
            }

            // Tombol Space -> Percepat typewriter dialog atau lanjutkan instruksi tur
            if (Input.GetKeyDown(KeyCode.Space))
            {
                if (CurrentState == PrologueState.Intro8_WizardFocusAndSpeech && _introSpeechStarted && !_isFadingOutBubble)
                {
                    if (!_isSentenceComplete && speechSentences != null && _currentSentenceIndex < speechSentences.Length)
                    {
                        _currentCharIndex = speechSentences[_currentSentenceIndex].Length;
                        if (_speechBubbleBodyText != null)
                            _speechBubbleBodyText.text = speechSentences[_currentSentenceIndex];
                        _isSentenceComplete = true;
                        _sentencePauseTimer = 0f;
                    }
                    else if (_isSentenceComplete)
                    {
                        _sentencePauseTimer = 999f;
                    }
                }
                else if (_instructionBoxRoot != null && _instructionBoxRoot.activeSelf && _instructionContinueButton != null && _instructionContinueButton.gameObject.activeSelf)
                {
                    _instructionContinueButton.onClick.Invoke();
                }
            }
        }

        public void SkipTutorial()
        {
            Debug.Log("[PrologueTutorial] Pemain memilih melewati tutorial (Skip).");
            if (alchemy != null)
            {
                alchemy.ClearAllPotions();
            }

            // Kembalikan Wizard ke posisi & skala awal saat di-skip di tengah cutscene
            Transform wt = GetWizardTransform();
            if (wt != null && _hasWizardInitialState)
            {
                wt.position = _wizardInitialPos;
                wt.localScale = _wizardInitialScale;
                var wc = wt.GetComponent<WizardController>();
                if (wc != null)
                    wc.ResetToCenter();
            }

            FinishPrologueTutorial();
        }

        void FinishPrologueTutorial()
        {
            Time.timeScale = 1f;
            _isCamMoving = false;
            _introSpeechStarted = false;
            ChangeState(PrologueState.Completed);

            ClearCutoutSpotlight();

            if (_screenFadeOverlay != null)
            {
                _screenFadeOverlay.color = new Color(0f, 0f, 0f, 0f);
                _screenFadeOverlay.raycastTarget = false;
                _screenFadeOverlay.gameObject.SetActive(false);
            }
            if (_speechBubbleRoot != null) _speechBubbleRoot.SetActive(false);
            if (_instructionBoxRoot != null) _instructionBoxRoot.SetActive(false);
            if (_skipButtonRoot != null) _skipButtonRoot.SetActive(false);
            if (_tutorialCanvas != null) _tutorialCanvas.gameObject.SetActive(false);

            // Pastikan seluruh HUD & tombol pause aktif kembali
            if (uiBridge != null)
            {
                if (uiBridge.bottomPanel != null) uiBridge.bottomPanel.SetActive(true);
                if (uiBridge.topPanel != null) uiBridge.topPanel.SetActive(true);
                if (uiBridge.hotbarRoot != null) uiBridge.hotbarRoot.SetActive(true);
                uiBridge.CloseCraftPanel();
                uiBridge.CloseRecipeDrawer();
            }
            ResolvePauseButtonObject();
            if (pauseButtonObject != null)
                pauseButtonObject.SetActive(true);

            // Pastikan Health Bar menara tetap aktif dan sinkron 20/20 selama gameplay berlangsung
            ResolveTowerHealthBarReferences();
            if (towerHealthBarCanvasObject != null)
                towerHealthBarCanvasObject.SetActive(true);
            if (TowerHealthManager.Instance != null)
                TowerHealthManager.Instance.SyncHealthBarUI();

            if (harvestPipes != null)
            {
                harvestPipes.productionEnabled = true;
                harvestPipes.gameObject.SetActive(true);
            }

            // Berikan 1x ramuan Gel Sabun Beku jika seluruh slot masih kosong agar pemain langsung punya amunisi
            if (alchemy != null && alchemy.PotionCount == 0)
            {
                alchemy.AddPotion(PotionType.GelSabunBeku, 1, true);
            }

            // Pastikan Wizard tampak penuh, animasi idle, dan placeholder Marie tetap tersembunyi
            SetWizardWalkAnimation(false);
            SetWizardAlpha(1f);
            HideMariePlaceholder();

            if (mainCamera != null)
            {
                float safeDefaultSize = ClampCameraZoom(defaultCameraSize);
                mainCamera.orthographicSize = safeDefaultSize;
                mainCamera.transform.position = ClampCameraPositionToBounds(GetArenaCenterWorldPos(), safeDefaultSize);
            }

            if (cameraRig != null)
            {
                cameraRig.enabled = true;
            }

            Transform wizT = GetWizardTransform();
            if (wizT != null)
            {
                var wc = wizT.GetComponent<WizardController>();
                if (wc == null) wc = wizT.gameObject.AddComponent<WizardController>();
                wc.enabled = true;
                wc.enableInput = true;
            }

            // Aktifkan kembali lemparan ramuan
            if (throwTargeting != null)
            {
                throwTargeting.enabled = true;
                throwTargeting.SetInputBlocked(false);
            }

            // Hapus zombie asam tutorial agar tidak tertinggal saat tutorial di-skip atau selesai
            if (_spawnedScoutZombie != null)
            {
                Destroy(_spawnedScoutZombie.gameObject);
            }
            _spawnedScoutZombie = null;
            _zombiePathFollower = null;

            // Jalankan WaveManager
            if (waveManager != null)
            {
                waveManager.ResumeAfterTutorial();
            }

            // Lepaskan tahanan ZombieIntroSpotlight agar spotlight zombie baru kembali aktif normal
            ZombieIntroSpotlight.IsPausedByTutorial = false;

            EnsureArenaActive();

            if (uiBridge != null)
            {
                uiBridge.RefreshUI(true);
            }

            Debug.Log("[PrologueTutorial] Tutorial selesai. Wave 1 dimulai.");
        }

        // ------------------------------------------------------------------
        // Wiring UI Tutorial Manual (Scene Hierarchy)
        // ------------------------------------------------------------------

        public void ResolveUIReferences()
        {
            if (tutorialCanvas == null)
            {
                tutorialCanvas = GetComponentInChildren<Canvas>(true);
                if (tutorialCanvas == null)
                {
                    GameObject cGo = GameObject.Find("Prologue_Tutorial_Canvas");
                    if (cGo != null) tutorialCanvas = cGo.GetComponent<Canvas>();
                }
            }

            if (tutorialCanvas == null) return;
            Transform cTrans = tutorialCanvas.transform;

            if (dimmerTop == null) dimmerTop = cTrans.Find("Dimmer_Top") as RectTransform;
            if (dimmerBottom == null) dimmerBottom = cTrans.Find("Dimmer_Bottom") as RectTransform;
            if (dimmerLeft == null) dimmerLeft = cTrans.Find("Dimmer_Left") as RectTransform;
            if (dimmerRight == null) dimmerRight = cTrans.Find("Dimmer_Right") as RectTransform;
            if (dimmerFull == null) dimmerFull = cTrans.Find("Dimmer_Full") as RectTransform;
            if (spotlightFrame == null) spotlightFrame = cTrans.Find("Spotlight_Frame") as RectTransform;
            if (spotlightFrame != null && (spotlightBorders == null || spotlightBorders.Length == 0))
            {
                spotlightBorders = spotlightFrame.GetComponentsInChildren<Image>(true);
            }
            if (screenFadeOverlay == null)
            {
                Transform fadeT = cTrans.Find("Screen_Fade_Overlay");
                if (fadeT != null) screenFadeOverlay = fadeT.GetComponent<Image>();
            }

            if (speechBubbleRoot == null)
            {
                Transform sbT = cTrans.Find("Marie_SpeechBubble");
                if (sbT != null) speechBubbleRoot = sbT.gameObject;
            }
            if (speechBubbleRoot != null)
            {
                if (speechBubbleCanvasGroup == null) speechBubbleCanvasGroup = speechBubbleRoot.GetComponent<CanvasGroup>();
                if (speechBubbleTitleText == null)
                {
                    Transform t = speechBubbleRoot.transform.Find("Title");
                    if (t != null) speechBubbleTitleText = t.GetComponent<TextMeshProUGUI>();
                }
                if (speechBubbleBodyText == null)
                {
                    Transform b = speechBubbleRoot.transform.Find("Body");
                    if (b != null) speechBubbleBodyText = b.GetComponent<TextMeshProUGUI>();
                }
            }

            if (instructionBoxRoot == null)
            {
                Transform ibT = cTrans.Find("Instruction_Box");
                if (ibT != null) instructionBoxRoot = ibT.gameObject;
            }
            if (instructionBoxRoot != null)
            {
                if (instructionStepBadge == null)
                {
                    Transform t = instructionBoxRoot.transform.Find("Badge");
                    if (t != null) instructionStepBadge = t.GetComponent<TextMeshProUGUI>();
                }
                if (instructionTitleText == null)
                {
                    Transform t = instructionBoxRoot.transform.Find("Title");
                    if (t != null) instructionTitleText = t.GetComponent<TextMeshProUGUI>();
                }
                if (instructionBodyText == null)
                {
                    Transform t = instructionBoxRoot.transform.Find("Body");
                    if (t != null) instructionBodyText = t.GetComponent<TextMeshProUGUI>();
                }
                if (instructionContinueButton == null)
                {
                    Transform t = instructionBoxRoot.transform.Find("Continue_Button");
                    if (t != null) instructionContinueButton = t.GetComponent<Button>();
                }
                if (instructionContinueButton != null && instructionContinueLabel == null)
                {
                    instructionContinueLabel = instructionContinueButton.GetComponentInChildren<TextMeshProUGUI>(true);
                }
            }

            if (skipButtonRoot == null)
            {
                Transform sbT = cTrans.Find("Skip_Button");
                if (sbT != null) skipButtonRoot = sbT.gameObject;
            }
            if (skipButtonRoot != null && skipButton == null)
            {
                skipButton = skipButtonRoot.GetComponent<Button>();
            }
        }

        void BindTutorialUI()
        {
            ResolveUIReferences();

            _tutorialCanvas = tutorialCanvas;
            if (_tutorialCanvas != null)
                _canvasRt = _tutorialCanvas.GetComponent<RectTransform>();
            else if (transform is RectTransform rt)
                _canvasRt = rt;

            _dimmerTop = dimmerTop;
            _dimmerBottom = dimmerBottom;
            _dimmerLeft = dimmerLeft;
            _dimmerRight = dimmerRight;
            _dimmerFull = dimmerFull;
            _spotlightFrameRt = spotlightFrame;
            _spotlightBorders = spotlightBorders;
            _screenFadeOverlay = screenFadeOverlay;

            _speechBubbleRoot = speechBubbleRoot;
            _speechBubbleRt = speechBubbleRoot != null ? speechBubbleRoot.GetComponent<RectTransform>() : null;
            _speechBubbleCg = speechBubbleCanvasGroup != null ? speechBubbleCanvasGroup : (speechBubbleRoot != null ? speechBubbleRoot.GetComponent<CanvasGroup>() : null);
            _speechBubbleTitleText = speechBubbleTitleText;
            _speechBubbleBodyText = speechBubbleBodyText;

            _instructionBoxRoot = instructionBoxRoot;
            _instructionBoxRt = instructionBoxRoot != null ? instructionBoxRoot.GetComponent<RectTransform>() : null;
            _instructionStepBadge = instructionStepBadge;
            _instructionTitleText = instructionTitleText;
            _instructionBodyText = instructionBodyText;
            _instructionContinueButton = instructionContinueButton;
            _instructionContinueLabel = instructionContinueLabel;

            _skipButtonRoot = skipButtonRoot;
            _skipButton = skipButton;

            if (_skipButton != null)
            {
                _skipButton.onClick.RemoveAllListeners();
                _skipButton.onClick.AddListener(SkipTutorial);
            }

            if (_instructionContinueLabel != null)
            {
                _instructionContinueLabel.text = continueLabelText;
            }

            if (_speechBubbleTitleText != null && !string.IsNullOrEmpty(speechBubbleTitle))
            {
                _speechBubbleTitleText.text = SanitizeTutorialText(speechBubbleTitle);
            }

            // Atur visibilitas awal tanpa menimpa styling/layout yang diatur di Edit Mode
            if (_speechBubbleRoot != null) _speechBubbleRoot.SetActive(false);
            if (_instructionBoxRoot != null) _instructionBoxRoot.SetActive(false);
            if (_skipButtonRoot != null) _skipButtonRoot.SetActive(false);
            if (_dimmerFull != null) _dimmerFull.gameObject.SetActive(false);
            if (_spotlightFrameRt != null) _spotlightFrameRt.gameObject.SetActive(false);
            if (_screenFadeOverlay != null) _screenFadeOverlay.gameObject.SetActive(false);

            TowerPipeHarvester.OnIngredientHarvested -= HandleIngredientHarvested;
            TowerPipeHarvester.OnIngredientHarvested += HandleIngredientHarvested;
        }

        void OnDestroy()
        {
            TowerPipeHarvester.OnIngredientHarvested -= HandleIngredientHarvested;
            if (Instance == this) Instance = null;
        }

        void HandleIngredientHarvested(IngredientType type)
        {
            // Panen via klik bubble ditangani langsung oleh TowerPipeHarvester.
            // Tahap akhir tutorial (Step8) memantau ActiveBubbleCount() untuk mendeteksi
            // semua bubble sudah dipanen. Handler ini disediakan untuk listener eksternal.
        }

        // ------------------------------------------------------------------
        // Ending / Victory Cutscene (State Machine berbasis Time.deltaTime, tanpa Coroutine)
        // ------------------------------------------------------------------

        /// <summary>
        /// Memulai sekuens Ending / Victory Cutscene setelah Boss di wave terakhir dikalahkan.
        /// Alur: Ending_Pause -> Ending_Bubble -> Ending_ZoomAndVanish -> Ending_ShowPanel.
        /// </summary>
        public void StartVictoryCutscene()
        {
            if (CurrentEndingState != EndingCutsceneState.None)
                return;

            ResolveReferences();
            BindTutorialUI();

            // Pastikan gameplay timeScale normal selama cutscene berlangsung
            Time.timeScale = 1f;

            // Hentikan timer HUD (Txt_HudTimer)
            GameOverPopupController popup = GameOverPopupController.Instance ?? FindObjectOfType<GameOverPopupController>();
            if (popup != null)
            {
                popup.FreezeHudTimer();
            }

            // Blokir input lemparan ramuan
            if (throwTargeting == null)
                throwTargeting = FindObjectOfType<ArenaThrowTargeting>();
            if (throwTargeting != null)
            {
                throwTargeting.SetInputBlocked(true);
            }

            // Nonaktifkan gerakan manual Wizard / Marie selama cutscene
            Transform wizT = GetWizardTransform();
            if (wizT != null)
            {
                WizardController wc = wizT.GetComponent<WizardController>();
                if (wc != null)
                    wc.enableInput = false;
            }
            SetWizardWalkAnimation(false);

            if (marie != null)
            {
                marie.enableInput = false;
            }

            // Tutup Craft_panel / Pause Menu dan sembunyikan seluruh HUD gameplay sejak awal Ending Cutscene
            if (uiBridge == null)
                uiBridge = GameplayUIBridge.Instance ?? FindObjectOfType<GameplayUIBridge>();
            if (uiBridge != null)
            {
                uiBridge.HideGameplayHUD();
            }
            if (harvestPipes != null)
            {
                harvestPipes.productionEnabled = false;
            }

            // Tahan spotlight zombie agar tidak menimpa cutscene ending
            ZombieIntroSpotlight.IsPausedByTutorial = true;

            // Kunci & fade-out BGM bertarung secara mulus selama jeda hening (Mathf.SmoothStep + unscaledDeltaTime)
            float pauseDur = Mathf.Max(0.2f, endingPauseDuration);
            GameAudioManager.Instance?.LockAndFadeOutGameplayBGM(pauseDur);

            _endingStateTimer = 0f;
            CurrentEndingState = EndingCutsceneState.Ending_Pause;
        }

        /// <summary>
        /// Mengembalikan kondisi kamera, visibilitas Wizard, dan state ending sebelum RETRY / reload scene.
        /// </summary>
        public void ResetAfterVictoryCutscene()
        {
            CurrentEndingState = EndingCutsceneState.None;
            _endingStateTimer = 0f;
            _endingBubbleFadingOut = false;
            _endingZoomActive = false;
            _endingZoomFinished = false;

            if (_speechBubbleRoot != null)
                _speechBubbleRoot.SetActive(false);
            if (_tutorialCanvas != null && CurrentState == PrologueState.Completed)
                _tutorialCanvas.gameObject.SetActive(false);

            Transform wizT = GetWizardTransform();
            if (wizT != null)
            {
                wizT.gameObject.SetActive(true);
                SetWizardAlpha(1f);
                SetWizardWalkAnimation(false);
                WizardController wc = wizT.GetComponent<WizardController>();
                if (wc != null)
                {
                    wc.enabled = true;
                    wc.enableInput = true;
                }
            }

            if (mainCamera == null)
                mainCamera = Camera.main;
            if (mainCamera != null)
            {
                float safeDefaultSize = ClampCameraZoom(defaultCameraSize > 0f ? defaultCameraSize : overviewOrthoSize);
                mainCamera.orthographicSize = safeDefaultSize;
                mainCamera.transform.position = ClampCameraPositionToBounds(GetArenaCenterWorldPos(), safeDefaultSize);
            }

            if (cameraRig != null)
                cameraRig.enabled = true;

            if (throwTargeting != null)
                throwTargeting.SetInputBlocked(false);

            GameplayUIBridge bridge = uiBridge != null ? uiBridge : (GameplayUIBridge.Instance ?? FindObjectOfType<GameplayUIBridge>());
            if (bridge != null)
                bridge.RestoreGameplayHUD();

            ZombieIntroSpotlight.IsPausedByTutorial = false;
        }

        void UpdateEndingCutscene()
        {
            if (mainCamera == null)
                mainCamera = Camera.main;

            // Kunci mutlak Z kamera pada -10f
            if (mainCamera != null && Mathf.Abs(mainCamera.transform.position.z - FixedCameraZ) > 0.001f)
            {
                Vector3 camPos = mainCamera.transform.position;
                camPos.z = FixedCameraZ;
                mainCamera.transform.position = camPos;
            }

            float dt = Time.unscaledDeltaTime;
            _endingStateTimer += dt;

            switch (CurrentEndingState)
            {
                case EndingCutsceneState.Ending_Pause:
                    UpdateEndingPause();
                    break;

                case EndingCutsceneState.Ending_Bubble:
                    UpdateEndingBubble(dt);
                    break;

                case EndingCutsceneState.Ending_ZoomAndVanish:
                    UpdateEndingZoomAndVanish(dt);
                    break;

                case EndingCutsceneState.Ending_ShowPanel:
                    UpdateEndingShowPanel();
                    break;
            }
        }

        void UpdateEndingPause()
        {
            if (_endingStateTimer >= Mathf.Max(0.2f, endingPauseDuration))
            {
                EnterEndingBubble();
            }
        }

        void EnterEndingBubble()
        {
            CurrentEndingState = EndingCutsceneState.Ending_Bubble;
            _endingStateTimer = 0f;

            // Aktifkan canvas speech bubble saja (tanpa dimmer, instruction box, skip button, atau screen fade)
            ClearCutoutSpotlight();
            if (_instructionBoxRoot != null) _instructionBoxRoot.SetActive(false);
            if (_skipButtonRoot != null) _skipButtonRoot.SetActive(false);
            if (_screenFadeOverlay != null) _screenFadeOverlay.gameObject.SetActive(false);
            if (_tutorialCanvas != null) _tutorialCanvas.gameObject.SetActive(true);

            if (_speechBubbleTitleText != null && !string.IsNullOrEmpty(speechBubbleTitle))
            {
                _speechBubbleTitleText.text = SanitizeTutorialText(speechBubbleTitle);
            }

            _endingSpeechSanitized = SanitizeTutorialText(
                string.IsNullOrEmpty(endingVictorySpeechText)
                    ? "Syukurlah... akhirnya semua zombie dan bosnya berhasil dilumpuhkan! Laboratorium ini selamat!"
                    : endingVictorySpeechText);

            _endingBubbleCharIndex = 0;
            _endingBubbleTypeTimer = 0f;
            _endingBubbleTypingDone = false;
            _endingBubbleHoldTimer = 0f;
            _endingBubbleFadingOut = false;
            _endingBubbleAlpha = 1f;

            if (_speechBubbleRoot != null)
                _speechBubbleRoot.SetActive(true);
            if (_speechBubbleCg != null)
                _speechBubbleCg.alpha = 1f;
            if (_speechBubbleBodyText != null)
                _speechBubbleBodyText.text = string.Empty;

            UpdateSpeechBubblePosition();
        }

        void UpdateEndingBubble(float dt)
        {
            UpdateSpeechBubblePosition();

            if (_endingBubbleFadingOut)
            {
                _endingBubbleAlpha -= dt * 3.0f;
                if (_speechBubbleCg != null)
                    _speechBubbleCg.alpha = Mathf.Clamp01(_endingBubbleAlpha);

                if (_endingBubbleAlpha <= 0f)
                {
                    if (_speechBubbleRoot != null)
                        _speechBubbleRoot.SetActive(false);
                    if (_tutorialCanvas != null && CurrentState == PrologueState.Completed)
                        _tutorialCanvas.gameObject.SetActive(false);

                    EnterEndingZoomAndVanish();
                }
                return;
            }

            bool skipPressed = Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space);

            if (!_endingBubbleTypingDone)
            {
                if (skipPressed)
                {
                    _endingBubbleCharIndex = _endingSpeechSanitized.Length;
                    if (_speechBubbleBodyText != null)
                        _speechBubbleBodyText.text = _endingSpeechSanitized;
                    _endingBubbleTypingDone = true;
                    _endingBubbleHoldTimer = 0f;
                    return;
                }

                _endingBubbleTypeTimer += dt;
                const float charInterval = 0.022f;
                while (_endingBubbleTypeTimer >= charInterval && _endingBubbleCharIndex < _endingSpeechSanitized.Length)
                {
                    _endingBubbleTypeTimer -= charInterval;
                    _endingBubbleCharIndex++;
                    if (_speechBubbleBodyText != null)
                        _speechBubbleBodyText.text = _endingSpeechSanitized.Substring(0, _endingBubbleCharIndex);
                }

                if (_endingBubbleCharIndex >= _endingSpeechSanitized.Length)
                {
                    _endingBubbleTypingDone = true;
                    _endingBubbleHoldTimer = 0f;
                }
            }
            else
            {
                _endingBubbleHoldTimer += dt;
                if (skipPressed || _endingBubbleHoldTimer >= Mathf.Max(0.5f, endingBubbleHoldDuration))
                {
                    _endingBubbleFadingOut = true;
                    _endingBubbleAlpha = 1f;
                }
            }
        }

        void EnterEndingZoomAndVanish()
        {
            CurrentEndingState = EndingCutsceneState.Ending_ZoomAndVanish;
            _endingStateTimer = 0f;
            _endingZoomElapsed = 0f;
            _endingZoomActive = true;
            _endingZoomFinished = false;
            _endingVanishDelayTimer = 0f;
            _endingVanishElapsed = 0f;

            if (mainCamera == null)
                mainCamera = Camera.main;

            if (cameraRig != null)
                cameraRig.enabled = false;

            if (mainCamera != null)
            {
                Vector3 startPos = mainCamera.transform.position;
                startPos.z = FixedCameraZ;
                _endingCamStartPos = startPos;
                _endingCamStartSize = ClampCameraZoom(mainCamera.orthographicSize);

                float desiredSize = endingZoomOrthoSize > 0f ? endingZoomOrthoSize : wizardFocusOrthoSize;
                _endingCamTargetSize = ClampCameraZoom(desiredSize);

                Vector3 targetPos = GetBalconyWorldPos();
                targetPos.z = FixedCameraZ;
                _endingCamTargetPos = ClampCameraPositionToBounds(targetPos, _endingCamTargetSize);
            }
        }

        void ApplyEndingCameraInLateUpdate(float unscaledDt)
        {
            if (CurrentEndingState != EndingCutsceneState.Ending_ZoomAndVanish || !_endingZoomActive || _endingZoomFinished)
                return;

            float zoomDur = Mathf.Max(0.1f, endingZoomDuration);
            _endingZoomElapsed += unscaledDt;
            float normalizedTime = Mathf.Clamp01(_endingZoomElapsed / zoomDur);
            float eased = Mathf.SmoothStep(0f, 1f, normalizedTime);

            if (mainCamera != null)
            {
                float nextSize = ClampCameraZoom(Mathf.Lerp(_endingCamStartSize, _endingCamTargetSize, eased));
                mainCamera.orthographicSize = nextSize;

                Vector3 rawPos = Vector3.Lerp(_endingCamStartPos, _endingCamTargetPos, eased);
                Vector3 clampedPos = ClampCameraPositionToBounds(rawPos, nextSize);
                clampedPos.z = FixedCameraZ;
                mainCamera.transform.position = clampedPos;
            }

            if (normalizedTime >= 1f)
            {
                _endingZoomActive = false;
                _endingZoomFinished = true;
                _endingVanishDelayTimer = 0f;
                _endingVanishElapsed = 0f;
            }
        }

        void UpdateEndingZoomAndVanish(float dt)
        {
            if (!_endingZoomFinished)
                return;

            // Jeda sebentar di posisi zoom sebelum karakter Wizard menghilang halus
            if (_endingVanishDelayTimer < Mathf.Max(0f, endingZoomHoldBeforeVanish))
            {
                _endingVanishDelayTimer += dt;
                return;
            }

            float vanishDur = Mathf.Max(0.1f, endingWizardVanishDuration);
            _endingVanishElapsed += dt;
            float vanishT = Mathf.Clamp01(_endingVanishElapsed / vanishDur);
            SetWizardAlpha(1f - vanishT);

            if (vanishT >= 1f)
            {
                SetWizardAlpha(0f);
                Transform wizT = GetWizardTransform();
                if (wizT != null)
                    wizT.gameObject.SetActive(false);

                // Pastikan seluruh HUD tetap tersembunyi selama jeda 1 detik sebelum GameEnd tampil
                GameplayUIBridge bridge = uiBridge != null ? uiBridge : (GameplayUIBridge.Instance ?? FindObjectOfType<GameplayUIBridge>());
                if (bridge != null)
                    bridge.HideGameplayHUD();
                GameOverPopupController.Instance?.SetHudForcedHidden(true);

                CurrentEndingState = EndingCutsceneState.Ending_ShowPanel;
                _endingStateTimer = 0f;
            }
        }

        void UpdateEndingShowPanel()
        {
            if (_endingStateTimer < Mathf.Max(0f, endingPanelDelay))
                return;

            CurrentEndingState = EndingCutsceneState.Ending_Completed;

            GameEndPanel gameEndPanel = GameEndPanel.Instance ?? FindObjectOfType<GameEndPanel>(true);
            if (gameEndPanel != null)
            {
                gameEndPanel.ShowVictory();
                return;
            }

            EndingVictoryPopupController victoryPopup =
                EndingVictoryPopupController.Instance ?? FindObjectOfType<EndingVictoryPopupController>();
            if (victoryPopup == null)
            {
                Canvas targetCanvas = FindObjectOfType<Canvas>();
                GameObject host = targetCanvas != null ? targetCanvas.gameObject : gameObject;
                victoryPopup = host.AddComponent<EndingVictoryPopupController>();
            }
            victoryPopup.ShowVictory();
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            ResolveUIReferences();
        }
#endif
    }
}