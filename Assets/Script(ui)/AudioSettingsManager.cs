using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;
using CuriesCrucible.Audio;

public class AudioSettingsManager : MonoBehaviour
{
    [Header("Audio Mixer")]
    public AudioMixer audioMixer;

    [Header("UI Sliders")]
    public Slider sliderMusic;
    public Slider sliderSFX;

    private const float SaveDebounceSeconds = 0.4f;
    private bool _prefsDirty;
    private float _prefsSaveTimer;

    void Start()
    {
        // Muat volume tersimpan (default 0.8f untuk BGM, 1.0f untuk SFX)
        float savedMusic = PlayerPrefs.GetFloat("SavedMusicVol", 0.8f);
        float savedSFX = PlayerPrefs.GetFloat("SavedSFXVol", 1f);

        if (sliderMusic != null) sliderMusic.SetValueWithoutNotify(savedMusic);
        if (sliderSFX != null) sliderSFX.SetValueWithoutNotify(savedSFX);

        SetMusicVolume(savedMusic);
        SetSFXVolume(savedSFX);
    }

    void Update()
    {
        if (!_prefsDirty) return;

        _prefsSaveTimer -= Time.unscaledDeltaTime;
        if (_prefsSaveTimer <= 0f)
        {
            FlushPlayerPrefs();
        }
    }

    void OnDisable()
    {
        FlushPlayerPrefs();
    }

    void OnDestroy()
    {
        FlushPlayerPrefs();
    }

    private void MarkPrefsDirty()
    {
        _prefsDirty = true;
        _prefsSaveTimer = SaveDebounceSeconds;
    }

    private void FlushPlayerPrefs()
    {
        if (!_prefsDirty) return;
        _prefsDirty = false;
        _prefsSaveTimer = 0f;
        PlayerPrefs.Save();
    }

    // Hubungkan ke Slider Music -> On Value Changed (Dynamic float)
    public void SetMusicVolume(float nilaiSlider)
    {
        if (audioMixer != null)
        {
            float dB = Mathf.Log10(Mathf.Clamp(nilaiSlider, 0.0001f, 1f)) * 20f;
            audioMixer.SetFloat("MusicVol", dB);
        }

        if (GameAudioManager.Instance != null)
        {
            GameAudioManager.Instance.SetBGMVolume(nilaiSlider);
        }
        else
        {
            PlayerPrefs.SetFloat("SavedMusicVol", nilaiSlider);
            MarkPrefsDirty();
        }
    }

    // Hubungkan ke Slider Sound Effect -> On Value Changed (Dynamic float)
    public void SetSFXVolume(float nilaiSlider)
    {
        if (audioMixer != null)
        {
            float dB = Mathf.Log10(Mathf.Clamp(nilaiSlider, 0.0001f, 1f)) * 20f;
            audioMixer.SetFloat("SFXVol", dB);
        }

        if (GameAudioManager.Instance != null)
        {
            GameAudioManager.Instance.SetSFXVolume(nilaiSlider);
        }
        else
        {
            PlayerPrefs.SetFloat("SavedSFXVol", nilaiSlider);
            MarkPrefsDirty();
        }
    }
}