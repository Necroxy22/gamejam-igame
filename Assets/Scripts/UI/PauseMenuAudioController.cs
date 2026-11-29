using System;
using CuriesCrucible.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CuriesCrucible.UI
{
    /// <summary>
    /// Mengontrol Mute Toggle & Volume Slider (Music/BGM dan SFX) pada Pause Menu.
    /// Sinkron 2 arah dengan <see cref="GameAudioManager"/> dan PlayerPrefs ("SavedMusicVol", "SavedSFXVol").
    /// Aturan teknis: Zero Coroutine, seluruh referensi UI via [SerializeField] Inspector.
    /// </summary>
    [DisallowMultipleComponent]
    public class PauseMenuAudioController : MonoBehaviour
    {
        private const float MuteThreshold = 0.001f;
        private const float DefaultUnmuteVolume = 0.5f;
        private const string PrefMusicKey = "SavedMusicVol";
        private const string PrefSfxKey = "SavedSFXVol";

        [Header("Music (BGM) Controls")]
        [SerializeField] private Button musicMuteButton;
        [SerializeField] private Image musicMuteIcon;
        [SerializeField] private Slider musicVolumeSlider;

        [Header("SFX Controls")]
        [SerializeField] private Button sfxMuteButton;
        [SerializeField] private Image sfxMuteIcon;
        [SerializeField] private Slider sfxVolumeSlider;

        [Header("Mute Sprites")]
        [SerializeField] private Sprite soundOnSprite;
        [SerializeField] private Sprite soundOffSprite;

        [Header("Mute Overlay Objects (opsional)")]
        [SerializeField] private GameObject musicMutedOverlay;
        [SerializeField] private GameObject sfxMutedOverlay;

        private const float SaveDebounceSeconds = 0.4f;
        private const float SliderClickSuppressionSeconds = 0.15f;

        private float _lastMusicVolume = 1.0f;
        private float _lastSfxVolume = 1.0f;
        private float _lastMusicSliderInteractionTime = -10f;
        private float _lastSfxSliderInteractionTime = -10f;
        private bool _isInitialized;
        private bool _prefsDirty;
        private float _prefsSaveTimer;

        private void Awake()
        {
            InitializeIfNeeded();
        }

        private void OnEnable()
        {
            InitializeIfNeeded();
            SyncUI();
        }

        private void Update()
        {
            if (!_prefsDirty)
                return;

            _prefsSaveTimer -= Time.unscaledDeltaTime;
            if (_prefsSaveTimer <= 0f)
                FlushPlayerPrefs();
        }

        private void OnDisable()
        {
            FlushPlayerPrefs();
            if (GameAudioManager.Instance != null)
                GameAudioManager.Instance.FlushPlayerPrefs();
        }

        private void OnDestroy()
        {
            FlushPlayerPrefs();

            if (musicMuteButton != null)
                musicMuteButton.onClick.RemoveListener(ToggleMusicMute);

            if (sfxMuteButton != null)
                sfxMuteButton.onClick.RemoveListener(ToggleSfxMute);

            if (musicVolumeSlider != null)
                musicVolumeSlider.onValueChanged.RemoveListener(OnMusicSliderChanged);

            if (sfxVolumeSlider != null)
                sfxVolumeSlider.onValueChanged.RemoveListener(OnSfxSliderChanged);
        }

        private void InitializeIfNeeded()
        {
            if (_isInitialized)
                return;

            ResolveButtonAndIcon(ref musicMuteButton, ref musicMuteIcon);
            ResolveButtonAndIcon(ref sfxMuteButton, ref sfxMuteIcon);

            if (musicMuteButton != null)
            {
                musicMuteButton.onClick.RemoveListener(ToggleMusicMute);
                musicMuteButton.onClick.AddListener(ToggleMusicMute);
            }

            if (sfxMuteButton != null)
            {
                sfxMuteButton.onClick.RemoveListener(ToggleSfxMute);
                sfxMuteButton.onClick.AddListener(ToggleSfxMute);
            }

            if (musicVolumeSlider != null)
            {
                musicVolumeSlider.minValue = 0f;
                musicVolumeSlider.maxValue = 1f;
                musicVolumeSlider.onValueChanged.RemoveListener(OnMusicSliderChanged);
                musicVolumeSlider.onValueChanged.AddListener(OnMusicSliderChanged);
                AttachSliderGuard(musicVolumeSlider, () => _lastMusicSliderInteractionTime = Time.unscaledTime);
            }

            if (sfxVolumeSlider != null)
            {
                sfxVolumeSlider.minValue = 0f;
                sfxVolumeSlider.maxValue = 1f;
                sfxVolumeSlider.onValueChanged.RemoveListener(OnSfxSliderChanged);
                sfxVolumeSlider.onValueChanged.AddListener(OnSfxSliderChanged);
                AttachSliderGuard(sfxVolumeSlider, () => _lastSfxSliderInteractionTime = Time.unscaledTime);
            }

            _isInitialized = true;
        }

        private static void ResolveButtonAndIcon(ref Button button, ref Image icon)
        {
            if (button == null && icon != null)
            {
                button = icon.GetComponent<Button>();
                if (button == null)
                    button = icon.gameObject.AddComponent<Button>();
            }

            if (button != null)
            {
                // Hindari transisi warna/sprite Button saat child Slider di-drag.
                button.transition = Selectable.Transition.None;

                if (icon == null)
                    icon = button.GetComponent<Image>();
            }
        }

        /// <summary>
        /// Menyinkronkan posisi kedua slider dan sprite kedua ikon dengan volume aktual saat ini.
        /// </summary>
        public void SyncUI()
        {
            float musicVol = GetCurrentMusicVolume();
            float sfxVol = GetCurrentSfxVolume();

            if (musicVol > MuteThreshold)
                _lastMusicVolume = musicVol;

            if (sfxVol > MuteThreshold)
                _lastSfxVolume = sfxVol;

            if (musicVolumeSlider != null)
                musicVolumeSlider.SetValueWithoutNotify(musicVol);

            if (sfxVolumeSlider != null)
                sfxVolumeSlider.SetValueWithoutNotify(sfxVol);

            UpdateMuteVisuals(musicMuteIcon, musicMutedOverlay, musicVol <= MuteThreshold);
            UpdateMuteVisuals(sfxMuteIcon, sfxMutedOverlay, sfxVol <= MuteThreshold);
        }

        public void ToggleMusicMute()
        {
            if (Time.unscaledTime - _lastMusicSliderInteractionTime < SliderClickSuppressionSeconds)
                return;

            float current = GetCurrentMusicVolume();
            bool isCurrentlyMuted = current <= MuteThreshold;

            if (!isCurrentlyMuted)
            {
                _lastMusicVolume = current > 0f ? current : 1f;
                ApplyMusicVolume(0f);
                if (musicVolumeSlider != null)
                    musicVolumeSlider.SetValueWithoutNotify(0f);
                UpdateMuteVisuals(musicMuteIcon, musicMutedOverlay, true);
            }
            else
            {
                float restored = _lastMusicVolume <= MuteThreshold ? DefaultUnmuteVolume : _lastMusicVolume;
                ApplyMusicVolume(restored);
                if (musicVolumeSlider != null)
                    musicVolumeSlider.SetValueWithoutNotify(restored);
                UpdateMuteVisuals(musicMuteIcon, musicMutedOverlay, false);
            }
        }

        public void ToggleSfxMute()
        {
            if (Time.unscaledTime - _lastSfxSliderInteractionTime < SliderClickSuppressionSeconds)
                return;

            float current = GetCurrentSfxVolume();
            bool isCurrentlyMuted = current <= MuteThreshold;

            if (!isCurrentlyMuted)
            {
                _lastSfxVolume = current > 0f ? current : 1f;
                ApplySfxVolume(0f);
                if (sfxVolumeSlider != null)
                    sfxVolumeSlider.SetValueWithoutNotify(0f);
                UpdateMuteVisuals(sfxMuteIcon, sfxMutedOverlay, true);
            }
            else
            {
                float restored = _lastSfxVolume <= MuteThreshold ? DefaultUnmuteVolume : _lastSfxVolume;
                ApplySfxVolume(restored);
                if (sfxVolumeSlider != null)
                    sfxVolumeSlider.SetValueWithoutNotify(restored);
                UpdateMuteVisuals(sfxMuteIcon, sfxMutedOverlay, false);
            }
        }

        private void OnMusicSliderChanged(float value)
        {
            _lastMusicSliderInteractionTime = Time.unscaledTime;
            bool isMuted = value <= MuteThreshold;
            float applied = isMuted ? 0f : Mathf.Clamp01(value);

            if (!isMuted)
                _lastMusicVolume = applied;

            ApplyMusicVolume(applied);
            UpdateMuteVisuals(musicMuteIcon, musicMutedOverlay, isMuted);
        }

        private void OnSfxSliderChanged(float value)
        {
            _lastSfxSliderInteractionTime = Time.unscaledTime;
            bool isMuted = value <= MuteThreshold;
            float applied = isMuted ? 0f : Mathf.Clamp01(value);

            if (!isMuted)
                _lastSfxVolume = applied;

            ApplySfxVolume(applied);
            UpdateMuteVisuals(sfxMuteIcon, sfxMutedOverlay, isMuted);
        }

        private void UpdateMuteVisuals(Image icon, GameObject mutedOverlay, bool isMuted)
        {
            if (icon != null)
            {
                Sprite target = isMuted ? soundOffSprite : soundOnSprite;
                if (target != null)
                    icon.sprite = target;
            }

            if (mutedOverlay != null)
            {
                // Jangan blokir klik tombol SoundSong / SoundSfx saat overlay mute aktif.
                Graphic overlayGraphic = mutedOverlay.GetComponent<Graphic>();
                if (overlayGraphic != null)
                    overlayGraphic.raycastTarget = false;

                if (mutedOverlay.activeSelf != isMuted)
                    mutedOverlay.SetActive(isMuted);
            }
        }

        private static float GetCurrentMusicVolume()
        {
            if (GameAudioManager.Instance != null)
                return Mathf.Clamp01(GameAudioManager.Instance.bgmVolume);

            return Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMusicKey, 1.0f));
        }

        private static float GetCurrentSfxVolume()
        {
            if (GameAudioManager.Instance != null)
                return Mathf.Clamp01(GameAudioManager.Instance.sfxVolume);

            return Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfxKey, 1.0f));
        }

        private void ApplyMusicVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            if (GameAudioManager.Instance != null)
            {
                GameAudioManager.Instance.SetBGMVolume(clamped);
            }
            else
            {
                PlayerPrefs.SetFloat(PrefMusicKey, clamped);
                MarkPrefsDirty();
            }
        }

        private void ApplySfxVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            if (GameAudioManager.Instance != null)
            {
                GameAudioManager.Instance.SetSFXVolume(clamped);
            }
            else
            {
                PlayerPrefs.SetFloat(PrefSfxKey, clamped);
                MarkPrefsDirty();
            }
        }

        private void MarkPrefsDirty()
        {
            _prefsDirty = true;
            _prefsSaveTimer = SaveDebounceSeconds;
        }

        private void FlushPlayerPrefs()
        {
            if (!_prefsDirty)
                return;

            _prefsDirty = false;
            _prefsSaveTimer = 0f;
            PlayerPrefs.Save();
        }

        private static void AttachSliderGuard(Slider slider, Action onInteract)
        {
            if (slider == null)
                return;

            SliderInteractionGuard guard = slider.GetComponent<SliderInteractionGuard>();
            if (guard == null)
                guard = slider.gameObject.AddComponent<SliderInteractionGuard>();

            guard.OnInteract = onInteract;
        }

        /// <summary>
        /// Menahan event IPointerClickHandler di objek Slider agar tidak naik ke parent Button
        /// (SoundSong / SoundSfx) saat user mengklik atau melepas drag Slider.
        /// </summary>
        private sealed class SliderInteractionGuard : MonoBehaviour,
            IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerUpHandler, IPointerClickHandler
        {
            public Action OnInteract;

            public void OnPointerDown(PointerEventData eventData) => OnInteract?.Invoke();
            public void OnBeginDrag(PointerEventData eventData) => OnInteract?.Invoke();
            public void OnDrag(PointerEventData eventData) => OnInteract?.Invoke();
            public void OnEndDrag(PointerEventData eventData) => OnInteract?.Invoke();
            public void OnPointerUp(PointerEventData eventData) => OnInteract?.Invoke();

            public void OnPointerClick(PointerEventData eventData)
            {
                OnInteract?.Invoke();
                eventData?.Use();
            }
        }
    }
}
