using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CuriesCrucible.Audio
{
    /// <summary>
    /// Singleton Audio Manager untuk mengelola BGM (smooth crossfade dua-source dengan loop aktif)
    /// dan SFX (random pitch &amp; variation).
    ///
    /// BGM selalu diputar dengan loop = true agar tidak pernah mati mendadak di tengah wave.
    /// Transisi antar trek menggunakan dual-AudioSource crossfade berbasis Update + Time.unscaledDeltaTime
    /// tanpa Coroutine.
    /// </summary>
    [DisallowMultipleComponent]
    public class GameAudioManager : MonoBehaviour
    {
        public static GameAudioManager Instance { get; private set; }

        /// <summary>Durasi cross-fade baku antar lagu (detik).</summary>
        public const float DefaultCrossfadeDuration = 1.25f;

        /// <summary>Durasi fade-out lembut di akhir lagu non-loop (detik).</summary>
        public const float EndOfTrackFadeOut = 1.0f;

        [Header("Audio Sources (Otomatis Dibuat jika Kosong)")]
        [Tooltip("AudioSource BGM utama (crossfade dua-source: source ini & bgmSourceB).")]
        public AudioSource bgmSource;

        [Tooltip("AudioSource BGM kedua untuk crossfade halus. Dibuat otomatis bila kosong.")]
        public AudioSource bgmSourceB;

        [Tooltip("AudioSource untuk sound effects (PlayOneShot).")]
        public AudioSource sfxSource;

        [Header("BGM Volume & Pengaturan")]
        [Range(0f, 1f)] public float bgmVolume = 1.0f;
        [Range(0f, 1f)] public float sfxVolume = 1.0f;

        [Tooltip("Durasi transisi cross-fade antar lagu (detik, disarankan 1.0f - 1.5f).")]
        [Min(0.1f)] public float crossfadeDuration = DefaultCrossfadeDuration;

        [Header("BGM Tracks")]
        [Tooltip("Musik Menu Utama (PotionMenu).")]
        public AudioClip menuMusic;

        [Tooltip("Musik Prolog / Tutorial di awal SampleScene (simplechemistry).")]
        public AudioClip prologueMusic;

        [Tooltip("Musik pertempuran Wave 1 (MariePOTIONWave1).")]
        public AudioClip wave1Music;

        [Tooltip("Musik pertempuran Wave 2 (MariePOTIONWave2).")]
        public AudioClip wave2Music;

        [Tooltip("Musik pertempuran Wave 3 & 4 (MariePOTIONWave3-4).")]
        public AudioClip wave3And4Music;

        [Tooltip("Musik pertempuran Wave 5 / Final (MariePOTIONWave5).")]
        public AudioClip wave5Music;

        [Tooltip("Musik jeda antar wave / sesi crafting (MariePOTIONinterlude).")]
        public AudioClip interludeMusic;

        [Tooltip("Musik kemenangan saat semua wave selesai (MariePOTIONEnding).")]
        public AudioClip endingMusic;

        [Tooltip("Musik kekalahan / continue saat menara hancur (MariePOTIONContinue).")]
        public AudioClip continueMusic;

        [Header("Audio Akhir Permainan (Game Over & Game End)")]
        [SerializeField] private AudioClip gameOverClip;
        [SerializeField] private AudioClip gameEndClip;
        [Range(0f, 1f)] [SerializeField] private float endResultVolume = 1f;

        [Header("SFX Clustered Audio Clips")]
        [Tooltip("Variasi suara lempar ramuan (throw1, throw2).")]
        public AudioClip[] throwClips = new AudioClip[0];

        [Tooltip("Variasi suara botol ramuan pecah (glass1, glass2).")]
        public AudioClip[] glassBreakClips = new AudioClip[0];

        [Header("UI SFX")]
        [Tooltip("Suara klik tombol antarmuka UI.")]
        public AudioClip buttonClickClip;

        [Header("Interaction SFX (opsional — aman bila kosong)")]
        [Tooltip("Diputar saat pemain zoom kamera (scroll/pinch). Cooldown singkat.")]
        public AudioClip sfxCameraZoom;
        [Tooltip("Diputar setiap kali tombol UI diklik.")]
        public AudioClip sfxButtonClick;
        [Tooltip("Diputar saat bahan dimasukkan ke slot kuali (slot1/slot2).")]
        public AudioClip sfxPlaceIngredient;
        [Tooltip("Diputar saat bahan dikeluarkan/dikembalikan dari slot kuali (termasuk Clear).")]
        public AudioClip sfxTakeIngredient;
        [Tooltip("Diputar saat pemain mengambil ramuan jadi dari kotak Hasil.")]
        public AudioClip sfxTakeResult;

        // Cooldown zoom kamera (unscaled time) agar scroll cepat tidak berisik.
        float _lastCameraZoomSfxTime = -999f;
        public float cameraZoomSfxCooldown = 0.15f;

        // WebGL Autoplay unlock: simpan BGM yang diminta sebelum interaksi klik/tombol pertama.
        AudioClip _pendingBgmClip;
        bool _pendingBgmRetry;
        bool _audioUnlockedByGesture;

        // Debounce PlayerPrefs.Save() agar tidak memicu FS.syncfs tiap frame saat drag slider di WebGL.
        const float PrefsSaveDebounceSeconds = 0.4f;
        bool _prefsDirty;
        float _prefsSaveTimer;

        enum BgmTransitionMode
        {
            None,
            WaitingClipLoad,
            Crossfade,
            FadeOut
        }

        BgmTransitionMode _transitionMode = BgmTransitionMode.None;
        AudioSource _transitionFrom;
        AudioSource _transitionTo;
        AudioSource _endResultSource;
        AudioClip _waitingCrossfadeClip;
        float _waitingCrossfadeDuration;
        float _transitionFromStartVol;
        float _transitionToStartVol;
        float _fadeOutStartVolA;
        float _fadeOutStartVolB;
        float _transitionElapsed;
        float _transitionDuration;

        enum EndResultAudioKind
        {
            None,
            GameOver,
            GameEnd
        }

        EndResultAudioKind _playedEndResultKind = EndResultAudioKind.None;
        bool _endResultAudioLocked;
        bool _lastFullscreenState;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // Handover clip: jika Instance lama belum punya clip (mis. dari scene tanpa AudioManager lengkap),
                // salin seluruh referensi clip dari AudioManager scene ini sebelum menghancurkan duplikatnya.
                if (Instance.CopyMissingClipsFrom(this))
                {
                    Instance.PreloadAllAudioClips();
                    if (!Instance.IsAnyBgmPlaying() && Instance._transitionMode == BgmTransitionMode.None)
                        Instance.HandleSceneBGM(SceneManager.GetActiveScene().name);
                }

                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            _lastFullscreenState = Screen.fullScreen;
            EnsureCursorUnlocked();

            EnsureAudioSources();
            LoadVolumeSettings();

#if UNITY_EDITOR
            AutoAssignClipsFromProject();
#endif
            PreloadAllAudioClips();
        }

        /// <summary>
        /// Preload seluruh BGM dan SFX saat inisialisasi agar tidak terjadi dekompresi sinkron / stutter
        /// pada frame yang sama saat kamera sedang melakukan zoom atau transisi BGM dimulai.
        /// </summary>
        public void PreloadAllAudioClips()
        {
            PreloadClip(menuMusic);
            PreloadClip(prologueMusic);
            PreloadClip(wave1Music);
            PreloadClip(wave2Music);
            PreloadClip(wave3And4Music);
            PreloadClip(wave5Music);
            PreloadClip(interludeMusic);
            PreloadClip(endingMusic);
            PreloadClip(continueMusic);
            PreloadClip(gameOverClip);
            PreloadClip(gameEndClip);

            PreloadClip(buttonClickClip);
            PreloadClip(sfxCameraZoom);
            PreloadClip(sfxButtonClick);
            PreloadClip(sfxPlaceIngredient);
            PreloadClip(sfxTakeIngredient);
            PreloadClip(sfxTakeResult);

            if (throwClips != null)
            {
                for (int i = 0; i < throwClips.Length; i++)
                    PreloadClip(throwClips[i]);
            }

            if (glassBreakClips != null)
            {
                for (int i = 0; i < glassBreakClips.Length; i++)
                    PreloadClip(glassBreakClips[i]);
            }
        }

        static void PreloadClip(AudioClip clip)
        {
            if (clip == null)
                return;

            if (clip.loadState == AudioDataLoadState.Unloaded)
                clip.LoadAudioData();
        }

        bool CopyMissingClipsFrom(GameAudioManager source)
        {
            if (source == null)
                return false;

            bool copiedAny = false;

            if (menuMusic == null && source.menuMusic != null) { menuMusic = source.menuMusic; copiedAny = true; }
            if (prologueMusic == null && source.prologueMusic != null) { prologueMusic = source.prologueMusic; copiedAny = true; }
            if (wave1Music == null && source.wave1Music != null) { wave1Music = source.wave1Music; copiedAny = true; }
            if (wave2Music == null && source.wave2Music != null) { wave2Music = source.wave2Music; copiedAny = true; }
            if (wave3And4Music == null && source.wave3And4Music != null) { wave3And4Music = source.wave3And4Music; copiedAny = true; }
            if (wave5Music == null && source.wave5Music != null) { wave5Music = source.wave5Music; copiedAny = true; }
            if (interludeMusic == null && source.interludeMusic != null) { interludeMusic = source.interludeMusic; copiedAny = true; }
            if (endingMusic == null && source.endingMusic != null) { endingMusic = source.endingMusic; copiedAny = true; }
            if (continueMusic == null && source.continueMusic != null) { continueMusic = source.continueMusic; copiedAny = true; }
            if (gameOverClip == null && source.gameOverClip != null) { gameOverClip = source.gameOverClip; copiedAny = true; }
            if (gameEndClip == null && source.gameEndClip != null) { gameEndClip = source.gameEndClip; copiedAny = true; }

            if ((throwClips == null || throwClips.Length == 0) && source.throwClips != null && source.throwClips.Length > 0)
            {
                throwClips = (AudioClip[])source.throwClips.Clone();
                copiedAny = true;
            }

            if ((glassBreakClips == null || glassBreakClips.Length == 0) && source.glassBreakClips != null && source.glassBreakClips.Length > 0)
            {
                glassBreakClips = (AudioClip[])source.glassBreakClips.Clone();
                copiedAny = true;
            }

            if (buttonClickClip == null && source.buttonClickClip != null) { buttonClickClip = source.buttonClickClip; copiedAny = true; }
            if (sfxCameraZoom == null && source.sfxCameraZoom != null) { sfxCameraZoom = source.sfxCameraZoom; copiedAny = true; }
            if (sfxButtonClick == null && source.sfxButtonClick != null) { sfxButtonClick = source.sfxButtonClick; copiedAny = true; }
            if (sfxPlaceIngredient == null && source.sfxPlaceIngredient != null) { sfxPlaceIngredient = source.sfxPlaceIngredient; copiedAny = true; }
            if (sfxTakeIngredient == null && source.sfxTakeIngredient != null) { sfxTakeIngredient = source.sfxTakeIngredient; copiedAny = true; }
            if (sfxTakeResult == null && source.sfxTakeResult != null) { sfxTakeResult = source.sfxTakeResult; copiedAny = true; }

            return copiedAny;
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            FlushPlayerPrefs();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused)
                FlushPlayerPrefs();
        }

        void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
                EnsureCursorUnlocked();
                return;
            }

            FlushPlayerPrefs();
        }

        static void EnsureCursorUnlocked()
        {
            if (Cursor.lockState != CursorLockMode.None)
                Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible)
                Cursor.visible = true;
        }

        void Start()
        {
            HandleSceneBGM(SceneManager.GetActiveScene().name);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            StopEndResultAudioImmediate();
            HandleSceneBGM(scene.name);
        }

        /// <summary>
        /// Menangani unlock Autoplay WebGL, debounce PlayerPrefs.Save(), dan transisi
        /// fade-in / fade-out / crossfade BGM berbasis Time.unscaledDeltaTime (tanpa Coroutine).
        /// </summary>
        void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (Screen.fullScreen != _lastFullscreenState)
            {
                _lastFullscreenState = Screen.fullScreen;
                EnsureCursorUnlocked();
            }

            UpdateWebGLAudioUnlock();
            UpdatePrefsSaveDebounce(dt);

            if (_transitionMode != BgmTransitionMode.None)
            {
                UpdateBgmTransition(dt);
            }
        }

        void UpdateWebGLAudioUnlock()
        {
            if (_audioUnlockedByGesture)
                return;

            bool gesture = Input.anyKeyDown
                || Input.GetMouseButtonDown(0)
                || Input.GetMouseButtonDown(1)
                || Input.GetMouseButtonDown(2)
                || Input.touchCount > 0;

            if (!gesture)
                return;

            _audioUnlockedByGesture = true;

            if (!_pendingBgmRetry || _pendingBgmClip == null)
                return;

            AudioClip clipToResume = _pendingBgmClip;
            _pendingBgmRetry = false;

            // Di WebGL, AudioContext yang sempat suspended membuat Play() awal gagal atau tertahan di time == 0.
            bool needsRestart = !IsAnyBgmPlaying() || GetActiveBgmTime() <= 0.01f;
            if (needsRestart)
            {
                EnsureAudioSources();
                StopAllBgmImmediate(clearPending: false);
                BeginCrossfade(clipToResume, Mathf.Min(0.6f, Mathf.Max(0.1f, crossfadeDuration)));
            }
        }

        bool IsAnyBgmPlaying()
        {
            return (bgmSource != null && bgmSource.isPlaying) || (bgmSourceB != null && bgmSourceB.isPlaying);
        }

        float GetActiveBgmTime()
        {
            float t = 0f;
            if (bgmSource != null && bgmSource.isPlaying)
                t = Mathf.Max(t, bgmSource.time);
            if (bgmSourceB != null && bgmSourceB.isPlaying)
                t = Mathf.Max(t, bgmSourceB.time);
            return t;
        }

        bool IsClipPlayingOnAnySource(AudioClip clip)
        {
            if (clip == null)
                return false;

            return (bgmSource != null && bgmSource.isPlaying && bgmSource.clip == clip) ||
                   (bgmSourceB != null && bgmSourceB.isPlaying && bgmSourceB.clip == clip);
        }

        /// <summary>
        /// Menghentikan seluruh BGM secara instan dan mereset posisi lagu ke detik 0 (time = 0f)
        /// agar BGM dari scene sebelumnya tidak bocor saat pindah scene / RETRY.
        /// </summary>
        public void StopBgmForSceneTransition()
        {
            StopEndResultAudioImmediate();
            StopAllBgmImmediate(clearPending: true);
            StopExternalMenuAudio();
        }

        void StopEndResultAudioImmediate()
        {
            _endResultAudioLocked = false;
            _playedEndResultKind = EndResultAudioKind.None;

            if (_endResultSource != null)
            {
                _endResultSource.Stop();
                if (_endResultSource.clip != null)
                    _endResultSource.time = 0f;
                _endResultSource.clip = null;
                _endResultSource.volume = 0f;
            }
        }

        void StopAllBgmImmediate(bool clearPending = true)
        {
            _transitionMode = BgmTransitionMode.None;
            _transitionFrom = null;
            _transitionTo = null;
            _waitingCrossfadeClip = null;

            if (clearPending)
            {
                _pendingBgmClip = null;
                _pendingBgmRetry = false;
            }

            if (bgmSource != null)
            {
                bgmSource.Stop();
                if (bgmSource.clip != null)
                    bgmSource.time = 0f;
                bgmSource.clip = null;
                bgmSource.volume = 0f;
            }

            if (bgmSourceB != null)
            {
                bgmSourceB.Stop();
                if (bgmSourceB.clip != null)
                    bgmSourceB.time = 0f;
                bgmSourceB.clip = null;
                bgmSourceB.volume = 0f;
            }
        }

        void UpdatePrefsSaveDebounce(float dt)
        {
            if (!_prefsDirty)
                return;

            _prefsSaveTimer -= dt;
            if (_prefsSaveTimer <= 0f)
                FlushPlayerPrefs();
        }

        void MarkPrefsDirty()
        {
            _prefsDirty = true;
            _prefsSaveTimer = PrefsSaveDebounceSeconds;
        }

        public void FlushPlayerPrefs()
        {
            if (!_prefsDirty)
                return;

            _prefsDirty = false;
            _prefsSaveTimer = 0f;
            PlayerPrefs.Save();
        }

        void ApplyEndOfTrackFade(AudioSource source)
        {
            if (source == null || !source.isPlaying || source.clip == null)
                return;

            float remaining = source.clip.length - source.time;
            if (remaining > EndOfTrackFadeOut || remaining <= 0f)
                return;

            float t = Mathf.Clamp01(remaining / EndOfTrackFadeOut);
            source.volume = Mathf.Min(source.volume, bgmVolume * t);
        }

        void HandleSceneBGM(string sceneName)
        {
            if (sceneName == "Main_Menu" || sceneName == "Credits")
            {
                StopExternalMenuAudio();
                PlayBGM(menuMusic, forceRestart: sceneName == "Main_Menu" && !IsClipPlayingOnAnySource(menuMusic));
            }
            else if (sceneName == "SampleScene")
            {
                // Pisahkan total BGM Main_Menu dengan SampleScene: hentikan & reset time = 0f lagu sebelumnya,
                // lalu mulai BGM prolog/tutorial (simplechemistry) dari awal dengan fade-in mulus.
                StopExternalMenuAudio();
                StopAllBgmImmediate(clearPending: true);

                if (FindObjectOfType<CuriesCrucible.Gameplay.WaveManager>() != null)
                {
                    PlayPrologueBGM(forceRestart: true);
                }
                else
                {
                    PlayBGM(GetWaveMusicClip(1), forceRestart: true);
                }
            }
        }

        /// <summary>
        /// Menghentikan / fade-out mulus apabila menuMusic sedang diputar atau tertunda.
        /// Aman dipanggil berulang saat pindah scene karena tidak me-restart fade yang sudah berjalan.
        /// </summary>
        public void StopMenuBGM(float fadeDuration = 0.5f)
        {
            if (_pendingBgmClip == menuMusic)
            {
                _pendingBgmClip = null;
                _pendingBgmRetry = false;
            }

            if (_waitingCrossfadeClip == menuMusic)
            {
                _waitingCrossfadeClip = null;
                if (_transitionMode == BgmTransitionMode.WaitingClipLoad)
                    _transitionMode = BgmTransitionMode.None;
            }

            bool menuPlayingOnA = bgmSource != null && bgmSource.isPlaying && (menuMusic == null || bgmSource.clip == menuMusic);
            bool menuPlayingOnB = bgmSourceB != null && bgmSourceB.isPlaying && (menuMusic == null || bgmSourceB.clip == menuMusic);

            if (!menuPlayingOnA && !menuPlayingOnB)
                return;

            // Jika sudah dalam proses fade-out tanpa target BGM baru, biarkan fade-out selesai mulus.
            if (_transitionMode == BgmTransitionMode.FadeOut)
                return;

            if (fadeDuration <= 0.01f)
                StopAllBgmImmediate();
            else
                StopBGM(fadeDuration);
        }

        /// <summary>
        /// Hentikan dan bersihkan AudioSource eksternal (mis. Persistentmusic / AudioSource bawaan Main_Menu)
        /// yang bukan milik GameAudioManager agar tidak bocor antar-scene.
        /// </summary>
        public void StopExternalMenuAudio()
        {
            AudioSource[] allSources = FindObjectsOfType<AudioSource>(true);
            for (int i = 0; i < allSources.Length; i++)
            {
                AudioSource src = allSources[i];
                if (src == null || src.gameObject == gameObject)
                    continue;

                bool isMenuClip = menuMusic != null && src.clip == menuMusic;
                bool isPersistentMenuObj = src.gameObject.name.IndexOf("Audio Source", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                           src.GetComponent("Persistentmusic") != null;

                if (isMenuClip || isPersistentMenuObj)
                {
                    src.Stop();
                    src.playOnAwake = false;
                    src.enabled = false;
                    if (src.gameObject.scene.name == "DontDestroyOnLoad")
                        Destroy(src.gameObject);
                }
            }
        }

        public void SetBGMVolume(float volume)
        {
            bgmVolume = Mathf.Clamp01(volume);
            if (_transitionMode == BgmTransitionMode.None)
            {
                if (bgmSource != null && bgmSource.clip != null && bgmSource.isPlaying)
                    bgmSource.volume = bgmVolume;

                if (bgmSourceB != null && bgmSourceB.clip != null && bgmSourceB.isPlaying)
                    bgmSourceB.volume = bgmVolume;
            }
            PlayerPrefs.SetFloat("SavedMusicVol", bgmVolume);
            MarkPrefsDirty();
        }

        public void SetSFXVolume(float volume)
        {
            sfxVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat("SavedSFXVol", sfxVolume);
            MarkPrefsDirty();
        }

        public void LoadVolumeSettings()
        {
            bgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("SavedMusicVol", 1f));
            sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("SavedSFXVol", 1f));

            if (bgmSource != null)
                bgmSource.volume = bgmVolume;

            if (bgmSourceB != null)
                bgmSourceB.volume = bgmVolume;
        }

        void OnDestroy()
        {
            FlushPlayerPrefs();
            if (Instance == this)
                Instance = null;
        }

        void EnsureAudioSources()
        {
            if (bgmSource == null)
            {
                bgmSource = gameObject.AddComponent<AudioSource>();
                ConfigureBgmSource(bgmSource);
            }

            if (bgmSourceB == null)
            {
                bgmSourceB = gameObject.AddComponent<AudioSource>();
                ConfigureBgmSource(bgmSourceB);
            }

            if (sfxSource == null)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
                sfxSource.playOnAwake = false;
                sfxSource.spatialBlend = 0f; // 2D Sound
                sfxSource.ignoreListenerPause = true; // tetap berbunyi saat Time.timeScale = 0 / listener pause
            }

            // Loop aktif mutlak untuk BGM agar lagu tidak pernah mati mendadak di tengah wave,
            // tetap berbunyi saat Time.timeScale = 0 / Pause.
            bgmSource.loop = true;
            bgmSource.ignoreListenerPause = true;
            bgmSourceB.loop = true;
            bgmSourceB.ignoreListenerPause = true;

            if (sfxSource != null)
                sfxSource.loop = false;

            if (_endResultSource == null)
            {
                _endResultSource = gameObject.AddComponent<AudioSource>();
                _endResultSource.playOnAwake = false;
                _endResultSource.spatialBlend = 0f;
                _endResultSource.ignoreListenerPause = true;
                _endResultSource.loop = false;
                _endResultSource.volume = 0f;
            }
        }

        static void ConfigureBgmSource(AudioSource source)
        {
            if (source == null)
                return;

            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f; // 2D Sound
            source.ignoreListenerPause = true; // tetap berbunyi saat Time.timeScale = 0 / listener pause
            source.volume = 0f;
        }

        // ------------------------------------------------------------------
        // BGM Playback & Crossfade Logic
        // ------------------------------------------------------------------

        public void PlayMenuBGM()
        {
            PlayBGM(menuMusic);
        }

        /// <summary>
        /// Memutar BGM prolog/tutorial (simplechemistry) dari detik ke-0 dengan fade-in mulus.
        /// </summary>
        public void PlayPrologueBGM(bool forceRestart = true)
        {
            AudioClip target = ResolvePrologueClip();
            PlayBGM(target, forceRestart);
        }

        /// <summary>
        /// Dipanggil oleh PrologueTutorialManager saat masuk tutorial/awal SampleScene:
        /// memastikan BGM prolog mulai fresh dari 0f (tidak me-restart ulang bila baru saja dimulai di frame load scene).
        /// </summary>
        public void EnsurePrologueBGMStartedFresh()
        {
            AudioClip target = ResolvePrologueClip();
            if (target == null)
                return;

            bool alreadyStartingFresh =
                ((_transitionMode == BgmTransitionMode.Crossfade && _transitionTo != null && _transitionTo.clip == target) ||
                 (_transitionMode == BgmTransitionMode.WaitingClipLoad && _waitingCrossfadeClip == target) ||
                 (_transitionMode == BgmTransitionMode.None && IsClipPlayingOnAnySource(target))) &&
                GetActiveBgmTime() <= 0.35f;

            if (alreadyStartingFresh)
                return;

            PlayBGM(target, forceRestart: true);
        }

        AudioClip ResolvePrologueClip()
        {
            if (prologueMusic != null)
                return prologueMusic;
            if (interludeMusic != null)
                return interludeMusic;
            return menuMusic;
        }

        /// <summary>Clip BGM yang dipakai untuk nomor wave (1-based). Dipakai WaveManager untuk sinkron durasi wave.</summary>
        public AudioClip GetWaveMusicClip(int waveNumber)
        {
            switch (waveNumber)
            {
                case 1:
                    return wave1Music;
                case 2:
                    return wave2Music;
                case 3:
                case 4:
                    return wave3And4Music;
                case 5:
                default:
                    return wave5Music != null ? wave5Music : wave3And4Music;
            }
        }

        /// <summary>
        /// Mainkan musik wave berdasarkan nomor wave (1-based: 1, 2, 3, 4, 5).
        /// - Wave 1 -> wave1Music
        /// - Wave 2 -> wave2Music
        /// - Wave 3 &amp; 4 -> wave3And4Music
        /// - Wave 5+ -> wave5Music
        /// </summary>
        public void PlayWaveBGM(int waveNumber)
        {
            PlayBGM(GetWaveMusicClip(waveNumber));
        }

        public void PlayInterludeBGM()
        {
            PlayBGM(interludeMusic);
        }

        public void PlayEndingBGM()
        {
            PlayBGM(endingMusic);
        }

        public void PlayContinueBGM()
        {
            PlayBGM(continueMusic);
        }

        /// <summary>
        /// Mengunci BGM gameplay agar tidak menyala lagi dan melakukan fade-out mulus selama jeda akhir permainan.
        /// </summary>
        public void LockAndFadeOutGameplayBGM(float fadeDuration = 1.0f)
        {
            bool alreadyLockedAndFading = _endResultAudioLocked && _transitionMode == BgmTransitionMode.FadeOut;
            _endResultAudioLocked = true;
            _pendingBgmClip = null;
            _pendingBgmRetry = false;
            _waitingCrossfadeClip = null;

            if (alreadyLockedAndFading)
                return;

            StopBGM(Mathf.Max(0.05f, fadeDuration));
        }

        /// <summary>
        /// Memastikan BGM gameplay berhenti penuh lalu memutar gameOverClip (jika tidak null),
        /// aman dari double-trigger.
        /// </summary>
        public void PlayGameOverAudio()
        {
            PlayEndResultAudioInternal(EndResultAudioKind.GameOver, gameOverClip);
        }

        /// <summary>
        /// Memastikan BGM gameplay berhenti penuh lalu memutar gameEndClip (jika tidak null),
        /// aman dari double-trigger.
        /// </summary>
        public void PlayGameEndAudio()
        {
            PlayEndResultAudioInternal(EndResultAudioKind.GameEnd, gameEndClip);
        }

        void PlayEndResultAudioInternal(EndResultAudioKind kind, AudioClip clip)
        {
            _endResultAudioLocked = true;
            StopAllBgmImmediate(clearPending: true);

            if (_playedEndResultKind == kind)
                return;

            _playedEndResultKind = kind;

            if (clip == null)
                return;

            EnsureAudioSources();
            PreloadClip(clip);

            _endResultSource.Stop();
            _endResultSource.clip = clip;
            _endResultSource.loop = false;
            _endResultSource.volume = Mathf.Clamp01(endResultVolume);
            _endResultSource.time = 0f;
            _endResultSource.Play();
        }

        /// <summary>
        /// Dipertahankan untuk kompatibilitas API; BGM sengaja tetap berbunyi saat Pause / Crafting.
        /// </summary>
        public void PauseBGM()
        {
        }

        /// <summary>Lanjutkan BGM bila sempat terjeda.</summary>
        public void ResumeBGM()
        {
            if (bgmSource != null)
                bgmSource.UnPause();

            if (bgmSourceB != null)
                bgmSourceB.UnPause();
        }

        /// <summary>
        /// Putar musik dengan cross-fade halus (dua AudioSource).
        /// Jika <paramref name="forceRestart"/> = false (default antar-wave), klip yang sama tidak di-restart.
        /// Jika <paramref name="forceRestart"/> = true (masuk SampleScene / RETRY), AudioSource dihentikan &amp; direset
        /// ke detik ke-0 lalu diputar dengan fade-in mulus dari volume 0.
        /// </summary>
        public void PlayBGM(AudioClip targetClip, bool forceRestart = false)
        {
            if (targetClip == null || _endResultAudioLocked)
                return;

            EnsureAudioSources();

            if (forceRestart)
            {
                StopAllBgmImmediate(clearPending: true);
                _pendingBgmClip = targetClip;
                if (!_audioUnlockedByGesture)
                    _pendingBgmRetry = true;

                if (!isActiveAndEnabled)
                {
                    ApplyClipImmediate(bgmSource, targetClip);
                    return;
                }

                BeginCrossfade(targetClip, Mathf.Max(0.1f, crossfadeDuration));
                return;
            }

            _pendingBgmClip = targetClip;
            if (!_audioUnlockedByGesture)
                _pendingBgmRetry = true;

            // Jika crossfade aktif sudah menuju klip yang sama, biarkan transisi mulus selesai.
            if (_transitionMode == BgmTransitionMode.WaitingClipLoad && _waitingCrossfadeClip == targetClip)
                return;

            if (_transitionMode == BgmTransitionMode.Crossfade &&
                _transitionTo != null && _transitionTo.clip == targetClip && _transitionTo.isPlaying)
            {
                _transitionTo.loop = true;
                return;
            }

            // Jika klip yang sama sedang berputar stabil tanpa transisi, jangan restart.
            if (_transitionMode == BgmTransitionMode.None)
            {
                if (bgmSource.clip == targetClip && bgmSource.isPlaying)
                {
                    bgmSource.loop = true;
                    bgmSource.volume = bgmVolume;
                    return;
                }

                if (bgmSourceB.clip == targetClip && bgmSourceB.isPlaying)
                {
                    bgmSourceB.loop = true;
                    bgmSourceB.volume = bgmVolume;
                    return;
                }
            }
            else if (_transitionFrom != null && _transitionFrom.clip == targetClip && _transitionFrom.isPlaying)
            {
                // Klip yang diminta sempat berada di jalur fade-out: batalkan fade-out dan naikkan kembali volumenya mulus.
                AudioSource recoverSource = _transitionFrom;
                AudioSource fadeOutSource = (_transitionMode == BgmTransitionMode.Crossfade && _transitionTo != recoverSource)
                    ? _transitionTo
                    : null;

                recoverSource.loop = true;
                _transitionFrom = fadeOutSource;
                _transitionTo = recoverSource;
                _transitionFromStartVol = (fadeOutSource != null && fadeOutSource.isPlaying) ? fadeOutSource.volume : 0f;
                _transitionToStartVol = recoverSource.volume;
                _transitionElapsed = 0f;
                _transitionDuration = Mathf.Max(0.1f, crossfadeDuration);
                _transitionMode = BgmTransitionMode.Crossfade;
                return;
            }

            if (!isActiveAndEnabled)
            {
                ApplyClipImmediate(bgmSource, targetClip);
                return;
            }

            BeginCrossfade(targetClip, Mathf.Max(0.1f, crossfadeDuration));
        }

        public void StopBGM(float fadeDuration = -1f)
        {
            _pendingBgmClip = null;
            _pendingBgmRetry = false;
            _waitingCrossfadeClip = null;

            bool playingA = bgmSource != null && bgmSource.isPlaying;
            bool playingB = bgmSourceB != null && bgmSourceB.isPlaying;
            if (!playingA && !playingB)
            {
                _transitionMode = BgmTransitionMode.None;
                _transitionFrom = null;
                _transitionTo = null;
                return;
            }

            float duration = fadeDuration > 0f ? fadeDuration : Mathf.Max(0.1f, crossfadeDuration);
            BeginFadeOutAll(Mathf.Max(0.01f, duration));
        }

        /// <summary>
        /// Cross-fade dua-source tanpa Coroutine (digerakkan Update + Time.unscaledDeltaTime):
        /// lagu lama memudar sementara lagu baru memudar masuk dari detik 0 dengan loop aktif.
        /// </summary>
        void BeginCrossfade(AudioClip newClip, float duration)
        {
            EnsureAudioSources();
            PreloadClip(newClip);

            if (newClip.loadState == AudioDataLoadState.Loading)
            {
                _waitingCrossfadeClip = newClip;
                _waitingCrossfadeDuration = duration;
                _transitionMode = BgmTransitionMode.WaitingClipLoad;
                return;
            }

            StartCrossfadeImmediate(newClip, duration);
        }

        void StartCrossfadeImmediate(AudioClip newClip, float duration)
        {
            _waitingCrossfadeClip = null;

            // Jika crossfade sebelumnya masih berjalan, hentikan source lama dengan bersih agar tidak bertumpuk.
            if (_transitionMode == BgmTransitionMode.Crossfade)
            {
                if (_transitionFrom != null && _transitionFrom != _transitionTo)
                {
                    _transitionFrom.Stop();
                    _transitionFrom.clip = null;
                    _transitionFrom.volume = 0f;
                }

                if (_transitionTo != null && bgmSource != _transitionTo)
                {
                    AudioSource old = bgmSource;
                    bgmSource = _transitionTo;
                    bgmSourceB = old;
                }
            }
            else if (_transitionMode == BgmTransitionMode.FadeOut)
            {
                // Hentikan source sekunder jika kedua source sedang fade-out agar tidak bertumpuk saat crossfade baru dimulai.
                if (bgmSourceB != null && bgmSourceB.isPlaying && bgmSource != null && bgmSource.isPlaying)
                {
                    bgmSourceB.Stop();
                    bgmSourceB.clip = null;
                    bgmSourceB.volume = 0f;
                }
            }

            AudioSource from = bgmSource;
            AudioSource to = bgmSourceB;

            // Pilih sumber yang tidak sedang dipakai sebagai target bila memungkinkan.
            if (to == null || (to.isPlaying && to.clip != newClip && from != null && !from.isPlaying))
            {
                AudioSource swap = from;
                from = to;
                to = swap;
            }

            if (to == null)
                to = from;

            _transitionFromStartVol = (from != null && from.isPlaying) ? from.volume : 0f;

            // Siapkan lagu baru dari awal, volume 0, dengan loop aktif agar tidak pernah mati di tengah wave.
            to.Stop();
            to.clip = newClip;
            to.loop = true;
            to.volume = 0f;
            to.time = 0f;
            to.Play();

            _transitionFrom = from;
            _transitionTo = to;
            _transitionFromStartVol = (from != null && from.isPlaying) ? from.volume : 0f;
            _transitionToStartVol = 0f;
            _transitionElapsed = 0f;
            _transitionDuration = duration;
            _transitionMode = BgmTransitionMode.Crossfade;
        }

        void BeginFadeOutAll(float duration)
        {
            _waitingCrossfadeClip = null;
            _transitionFrom = (bgmSource != null && bgmSource.isPlaying) ? bgmSource : bgmSourceB;
            _transitionTo = null;
            _fadeOutStartVolA = (bgmSource != null && bgmSource.isPlaying) ? bgmSource.volume : 0f;
            _fadeOutStartVolB = (bgmSourceB != null && bgmSourceB.isPlaying) ? bgmSourceB.volume : 0f;
            _transitionFromStartVol = _transitionFrom != null ? _transitionFrom.volume : 0f;
            _transitionToStartVol = 0f;
            _transitionElapsed = 0f;
            _transitionDuration = duration;
            _transitionMode = BgmTransitionMode.FadeOut;
        }

        void UpdateBgmTransition(float dt)
        {
            if (_transitionMode == BgmTransitionMode.WaitingClipLoad)
            {
                if (_waitingCrossfadeClip == null)
                {
                    _transitionMode = BgmTransitionMode.None;
                    return;
                }

                if (_waitingCrossfadeClip.loadState == AudioDataLoadState.Loading)
                    return;

                AudioClip readyClip = _waitingCrossfadeClip;
                float readyDuration = _waitingCrossfadeDuration;
                _waitingCrossfadeClip = null;
                _transitionMode = BgmTransitionMode.None;

                if (readyClip.loadState == AudioDataLoadState.Loaded)
                    StartCrossfadeImmediate(readyClip, readyDuration);

                return;
            }

            _transitionElapsed += dt;
            float t = _transitionDuration > 0f ? Mathf.Clamp01(_transitionElapsed / _transitionDuration) : 1f;
            float eased = Mathf.SmoothStep(0f, 1f, t);

            if (_transitionMode == BgmTransitionMode.Crossfade)
            {
                if (_transitionFrom != null && _transitionFrom != _transitionTo)
                    _transitionFrom.volume = Mathf.Lerp(_transitionFromStartVol, 0f, eased);

                if (_transitionTo != null)
                    _transitionTo.volume = Mathf.Lerp(_transitionToStartVol, bgmVolume, eased);

                if (t < 1f)
                    return;

                if (_transitionTo != null)
                {
                    _transitionTo.loop = true;
                    _transitionTo.volume = bgmVolume;
                }

                if (_transitionFrom != null && _transitionFrom != _transitionTo)
                {
                    _transitionFrom.Stop();
                    _transitionFrom.clip = null;
                    _transitionFrom.volume = 0f;
                }

                // Jadikan `_transitionTo` sebagai sumber utama agar pelacakan klip selalu konsisten.
                if (_transitionTo != null && bgmSource != _transitionTo)
                {
                    AudioSource old = bgmSource;
                    bgmSource = _transitionTo;
                    bgmSourceB = old;
                }
            }
            else if (_transitionMode == BgmTransitionMode.FadeOut)
            {
                if (bgmSource != null && bgmSource.isPlaying)
                    bgmSource.volume = Mathf.Lerp(_fadeOutStartVolA, 0f, eased);

                if (bgmSourceB != null && bgmSourceB.isPlaying)
                    bgmSourceB.volume = Mathf.Lerp(_fadeOutStartVolB, 0f, eased);

                if (t < 1f)
                    return;

                if (bgmSource != null)
                {
                    bgmSource.Stop();
                    bgmSource.clip = null;
                    bgmSource.volume = 0f;
                }

                if (bgmSourceB != null)
                {
                    bgmSourceB.Stop();
                    bgmSourceB.clip = null;
                    bgmSourceB.volume = 0f;
                }
            }

            _transitionMode = BgmTransitionMode.None;
            _transitionFrom = null;
            _transitionTo = null;
        }

        void ApplyClipImmediate(AudioSource source, AudioClip clip)
        {
            if (source == null)
                return;

            source.clip = clip;
            source.loop = true;
            source.volume = bgmVolume;
            source.time = 0f;
            source.Play();
        }

        // ------------------------------------------------------------------
        // SFX Playback Logic (Pitch Variation & Random Selection)
        // ------------------------------------------------------------------

        /// <summary>
        /// Mainkan efek suara lemparan ramuan dengan variasi pitch 0.95f - 1.05f.
        /// </summary>
        public void PlayThrowSFX()
        {
            PlayRandomSFX(throwClips, 0.95f, 1.05f);
        }

        /// <summary>
        /// Mainkan efek suara botol ramuan pecah di target/tanah dengan variasi pitch 0.95f - 1.05f.
        /// </summary>
        public void PlayGlassBreakSFX()
        {
            PlayRandomSFX(glassBreakClips, 0.95f, 1.05f);
        }

        /// <summary>
        /// Mainkan efek suara klik tombol antarmuka UI dengan variasi pitch halus.
        /// Jika buttonClickClip kosong (null), langsung return tanpa memutar suara.
        /// </summary>
        public void PlayButtonClickSFX()
        {
            if (buttonClickClip == null)
                return;

            PlaySFX(buttonClickClip, 0.98f, 1.02f);
        }

        /// <summary>
        /// Mainkan klip acak dari array dengan variasi pitch dinamis.
        /// </summary>
        public void PlayRandomSFX(AudioClip[] clips, float minPitch = 0.95f, float maxPitch = 1.05f)
        {
            if (clips == null || clips.Length == 0)
                return;

            EnsureAudioSources();

            List<AudioClip> validClips = new List<AudioClip>();
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null)
                    validClips.Add(clips[i]);
            }

            if (validClips.Count == 0)
                return;

            AudioClip chosen = validClips[Random.Range(0, validClips.Count)];
            PlaySFX(chosen, minPitch, maxPitch);
        }

        // ------------------------------------------------------------------
        // Interaction SFX (Camera Zoom / Button / Place / Take / Result)
        // Semua aman bila clip belum diisi (null) — tidak melempar exception.
        // ------------------------------------------------------------------

        /// <summary>Zoom kamera (scroll/pinch) dengan cooldown singkat berbasis unscaled time.</summary>
        public void PlayCameraZoomSFX()
        {
            if (sfxCameraZoom == null)
                return;

            float now = Time.unscaledTime;
            if (now - _lastCameraZoomSfxTime < cameraZoomSfxCooldown)
                return;

            _lastCameraZoomSfxTime = now;
            PlaySFX(sfxCameraZoom, 0.97f, 1.03f);
        }

        /// <summary>Klik tombol UI (memakai sfxButtonClick, fallback ke buttonClickClip; diam bila keduanya null).</summary>
        public void PlayUIButtonClickSFX()
        {
            if (sfxButtonClick != null)
                PlaySFX(sfxButtonClick, 0.98f, 1.02f);
            else if (buttonClickClip != null)
                PlaySFX(buttonClickClip, 0.98f, 1.02f);
        }

        /// <summary>Bahan dimasukkan ke slot kuali.</summary>
        public void PlayPlaceIngredientSFX()
        {
            if (sfxPlaceIngredient != null)
                PlaySFX(sfxPlaceIngredient, 0.96f, 1.04f);
        }

        /// <summary>Bahan dikeluarkan/dikembalikan dari slot kuali.</summary>
        public void PlayTakeIngredientSFX()
        {
            if (sfxTakeIngredient != null)
                PlaySFX(sfxTakeIngredient, 0.96f, 1.04f);
        }

        /// <summary>Ramuan jadi diambil dari kotak Hasil.</summary>
        public void PlayTakeResultSFX()
        {
            if (sfxTakeResult != null)
                PlaySFX(sfxTakeResult, 0.97f, 1.03f);
        }

        /// <summary>
        /// Mainkan satu SFX clip dengan variasi pitch.
        /// </summary>
        public void PlaySFX(AudioClip clip, float minPitch = 0.95f, float maxPitch = 1.05f)
        {
            if (clip == null)
                return;

            EnsureAudioSources();

            sfxSource.pitch = Random.Range(minPitch, maxPitch);
            sfxSource.PlayOneShot(clip, sfxVolume);
        }

#if UNITY_EDITOR
        void Reset()
        {
            AutoAssignClipsFromProject();
        }

        [ContextMenu("Auto Assign Audio Clips")]
        public void AutoAssignClipsFromProject()
        {
            string basePath = "Assets/Sound/OST+Soundeffects/";

            if (menuMusic == null)
            {
                menuMusic = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "PotionMenu.wav")
                            ?? UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "simplechemistry.mp3");
            }

            if (prologueMusic == null)
            {
                prologueMusic = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "simplechemistry.mp3")
                                ?? UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/simplechemistry.mp3");
            }

            if (wave1Music == null)
                wave1Music = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "MariePOTIONWave1.mp3");

            if (wave2Music == null)
                wave2Music = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "MariePOTIONWave2.mp3");

            if (wave3And4Music == null)
                wave3And4Music = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "MariePOTIONWave3-4.mp3");

            if (wave5Music == null)
                wave5Music = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "MariePOTIONWave5.mp3");

            if (interludeMusic == null)
                interludeMusic = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "MariePOTIONinterlude.mp3");

            if (endingMusic == null)
                endingMusic = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "MariePOTIONEnding.mp3");

            if (throwClips == null || throwClips.Length == 0)
            {
                var t1 = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "throw1/throw1.MP3");
                var t2 = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "throw2/throw2.MP3");
                var list = new List<AudioClip>();
                if (t1 != null) list.Add(t1);
                if (t2 != null) list.Add(t2);
                throwClips = list.ToArray();
            }

            if (glassBreakClips == null || glassBreakClips.Length == 0)
            {
                var g1 = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "glass1/glass1.MP3");
                var g2 = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(basePath + "glass2/glass2.MP3");
                var list = new List<AudioClip>();
                if (g1 != null) list.Add(g1);
                if (g2 != null) list.Add(g2);
                glassBreakClips = list.ToArray();
            }
        }
#endif
    }
}
