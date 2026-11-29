using CuriesCrucible.Audio;
using CuriesCrucible.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CuriesCrucible.UI
{
    /// <summary>
    /// Manajer Alur Permainan Steampunk (Game Flow UI):
    /// Mengelola dan menampilkan 3 panel overlay interaktif (Pause, Game Over, Victory).
    ///
    /// Catatan: Seluruh pembuatan panel secara prosedural dan penimpaan gaya visual telah dihapus.
    /// Ketiga panel kini dibuat manual di Scene Editor dan dihubungkan lewat Inspector
    /// (<see cref="pausePanel"/>, <see cref="gameOverPanel"/>, <see cref="victoryPanel"/>).
    /// Skrip ini hanya mengatur status, mengisi teks, menonaktifkan/mengaktifkan panel, dan timeScale.
    ///
    /// 100% Kompatibel WebGL & Unity 2022.3+, bebas duplikasi panel overlay.
    /// </summary>
    [DisallowMultipleComponent]
    public class SteampunkGameFlowUI : MonoBehaviour
    {
        public static SteampunkGameFlowUI Instance { get; private set; }

        public enum FlowPanelState
        {
            None,
            Pause,
            GameOver,
            Victory
        }

        public FlowPanelState CurrentState { get; private set; } = FlowPanelState.None;
        public bool IsPaused => CurrentState == FlowPanelState.Pause;
        public bool IsGameOver => CurrentState == FlowPanelState.GameOver;
        public bool IsVictory => CurrentState == FlowPanelState.Victory;

        [Header("Panel (hubungkan manual ke panel buatan sendiri di Scene Editor)")]
        [Tooltip("Panel Pause buatan sendiri di Scene Editor.")]
        [SerializeField] private GameObject pausePanel;

        [Tooltip("Panel Game Over buatan sendiri di Scene Editor.")]
        [SerializeField] private GameObject gameOverPanel;

        [Tooltip("Panel Victory buatan sendiri di Scene Editor.")]
        [SerializeField] private GameObject victoryPanel;

        [Header("Teks Status (opsional, hubungkan manual di Scene Editor)")]
        [Tooltip("Teks subjudul pada panel Pause (mis. info gelombang).")]
        [SerializeField] private TMP_Text pauseSubtitleText;

        [Tooltip("Teks statistik pada panel Pause.")]
        [SerializeField] private TMP_Text pauseStatsText;

        [Tooltip("Teks statistik pada panel Game Over.")]
        [SerializeField] private TMP_Text gameOverStatsText;

        [Tooltip("Teks statistik pada panel Victory.")]
        [SerializeField] private TMP_Text victoryStatsText;

        [Header("Format Teks Status (bisa diedit di Inspector)")]
        [Tooltip("Format subjudul Pause. {0} = wave aktif, {1} = total wave.")]
        [SerializeField] private string pauseSubtitleFormat = "• GELOMBANG {0} DARI {1} •";
        [TextArea(3, 6)]
        [SerializeField] private string pauseStatsFormat =
            "<b><color=#F2C15A>STATUS LABORATORIUM:</color></b>\n" +
            "• Integritas Menara : <b>{0} / {1} HP</b>\n" +
            "• Mutan Dinetralkan : <b>{2} Mutan</b>\n" +
            "• Formulasi Ramuan  : <b>Siap Digunakan</b>\n\n" +
            "<i>Waktu dihentikan. Siapkan formula penetral terbaikmu sebelum melanjutkan!</i>";
        [TextArea(3, 6)]
        [SerializeField] private string gameOverStatsFormat =
            "<b><color=#F2C15A>RINGKASAN PERTAHANAN:</color></b>\n" +
            "• Gelombang Tercapai : <b>Wave {0} dari {1}</b>\n" +
            "• Mutan Dinetralkan  : <b>{2} Mutan</b>\n" +
            "• Sisa Integritas   : <b>0 HP (HANCUR)</b>\n\n" +
            "<i>Kuali laboratorium utama telah ditembus oleh wabah mutan. Evaluasi kembali komposisi pH serta susun ramuan penahanmu sebelum gelombang mendekat!</i>";
        [TextArea(3, 6)]
        [SerializeField] private string victoryStatsFormat =
            "<b><color=#F2C15A>PENCAPAIAN MARIE CURIE:</color></b>\n" +
            "• Gelombang Selesai  : <b>{0} / {0} Tuntas Sempurna</b>\n" +
            "• Integritas Menara  : <b>{1} / {2} HP Bertahan</b>\n" +
            "• Mutan Dinetralkan  : <b>{3} Mutan</b>\n\n" +
            "<i>Formula kesetimbangan kimia Marie Curie berhasil menetralkan seluruh wabah mutan! Menara laboratorium kokoh berdiri dan kota terselamatkan dari bencana.</i>";

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        void Start()
        {
            // Subscribe ke event game over menara
            if (TowerHealthManager.Instance != null)
            {
                TowerHealthManager.Instance.OnGameOver += HandleTowerDestroyed;
            }

            // Sambungkan ke tombol pause di Top HUD jika ada
            WireHUDPauseButton();
        }

        void OnDestroy()
        {
            if (TowerHealthManager.Instance != null)
            {
                TowerHealthManager.Instance.OnGameOver -= HandleTowerDestroyed;
            }

            if (Instance == this)
                Instance = null;
        }

        void Update()
        {
            CheckGameConditions();
            HandleInput();
        }

        void HandleInput()
        {
            // Tombol Escape atau P untuk Pause
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))
            {
                // Jangan buka pause jika spotlight zombie baru sedang aktif
                if (ZombieIntroSpotlight.IsSpotlightActive)
                    return;

                // Jangan buka pause jika tutorial prolog masih berlangsung
                PrologueTutorialManager ptm = PrologueTutorialManager.Instance;
                if (ptm != null && ptm.CurrentState != PrologueState.Completed && ptm.CurrentState != PrologueState.NotStarted)
                    return;

                if (CurrentState == FlowPanelState.Pause)
                {
                    Resume();
                }
                else if (CurrentState == FlowPanelState.None)
                {
                    ShowPause();
                }
            }
        }

        void CheckGameConditions()
        {
            if (CurrentState == FlowPanelState.GameOver || CurrentState == FlowPanelState.Victory)
                return;

            // Kondisi Menara Runtuh (Game Over)
            if (TowerHealthManager.Instance != null && TowerHealthManager.Instance.Health <= 0)
            {
                ShowGameOver();
                return;
            }

            // Kondisi Menang (Victory): seluruh wave selesai
            if (WaveManager.Instance != null && WaveManager.Instance.IsGameComplete)
            {
                ShowVictory();
            }
        }

        void HandleTowerDestroyed()
        {
            ShowGameOver();
        }

        public void WireHUDPauseButton()
        {
            if (GameplayUIBridge.Instance != null && GameplayUIBridge.Instance.pauseOpenButton != null)
            {
                GameplayUIBridge.Instance.pauseOpenButton.onClick.RemoveListener(TogglePause);
                GameplayUIBridge.Instance.pauseOpenButton.onClick.AddListener(TogglePause);
            }
        }

        // ==================================================================
        // Public API Kontrol Panel
        // ==================================================================

        public void TogglePause()
        {
            if (CurrentState == FlowPanelState.GameOver || CurrentState == FlowPanelState.Victory)
                return;

            if (CurrentState == FlowPanelState.Pause)
                Resume();
            else
                ShowPause();
        }

        public void ShowPause()
        {
            if (CurrentState == FlowPanelState.GameOver || CurrentState == FlowPanelState.Victory)
                return;

            HideAllPanels();

            CurrentState = FlowPanelState.Pause;
            Time.timeScale = 0f;

            // Perbarui info wave saat ini
            int currentWave = (WaveManager.Instance != null) ? WaveManager.Instance.CurrentWaveIndex + 1 : 1;
            int totalWaves  = (WaveManager.Instance != null && WaveManager.Instance.TotalWaves > 0) ? WaveManager.Instance.TotalWaves : 5;
            int hp          = (TowerHealthManager.Instance != null) ? TowerHealthManager.Instance.Health : 20;
            int maxHp       = (TowerHealthManager.Instance != null) ? TowerHealthManager.Instance.maxHealth : 20;
            int neutralized = ZombieChemicalEntity.TotalZombiesNeutralized;

            if (pauseSubtitleText != null)
                pauseSubtitleText.text = string.Format(pauseSubtitleFormat, currentWave, totalWaves);

            if (pauseStatsText != null)
            {
                pauseStatsText.text = string.Format(pauseStatsFormat, hp, maxHp, neutralized);
            }

            if (pausePanel != null)
                pausePanel.SetActive(true);
        }

        public void Resume()
        {
            if (CurrentState != FlowPanelState.Pause)
                return;

            if (pausePanel != null)
                pausePanel.SetActive(false);

            CurrentState = FlowPanelState.None;
            Time.timeScale = 1f;
        }

        public void ShowGameOver()
        {
            if (CurrentState == FlowPanelState.GameOver)
                return;

            HideAllPanels();

            CurrentState = FlowPanelState.GameOver;
            Time.timeScale = 0f;

            // Mainkan BGM Continue / Kalah
            GameAudioManager.Instance?.PlayContinueBGM();

            int waveReached = (WaveManager.Instance != null) ? WaveManager.Instance.CurrentWaveIndex + 1 : 1;
            int totalWaves  = (WaveManager.Instance != null && WaveManager.Instance.TotalWaves > 0) ? WaveManager.Instance.TotalWaves : 5;
            int neutralized = ZombieChemicalEntity.TotalZombiesNeutralized;

            if (gameOverStatsText != null)
            {
                gameOverStatsText.text = string.Format(gameOverStatsFormat, waveReached, totalWaves, neutralized);
            }

            if (gameOverPanel != null)
                gameOverPanel.SetActive(true);
        }

        public void ShowVictory()
        {
            if (CurrentState == FlowPanelState.Victory)
                return;

            HideAllPanels();

            CurrentState = FlowPanelState.Victory;
            Time.timeScale = 0f;

            // Mainkan BGM Kemenangan
            GameAudioManager.Instance?.PlayEndingBGM();

            int hp          = (TowerHealthManager.Instance != null) ? TowerHealthManager.Instance.Health : 20;
            int maxHp       = (TowerHealthManager.Instance != null) ? TowerHealthManager.Instance.maxHealth : 20;
            int totalWaves  = (WaveManager.Instance != null && WaveManager.Instance.TotalWaves > 0) ? WaveManager.Instance.TotalWaves : 5;
            int neutralized = ZombieChemicalEntity.TotalZombiesNeutralized;

            if (victoryStatsText != null)
            {
                victoryStatsText.text = string.Format(victoryStatsFormat, totalWaves, hp, maxHp, neutralized);
            }

            if (victoryPanel != null)
                victoryPanel.SetActive(true);
        }

        public void RestartGame()
        {
            Time.timeScale = 1f;
            CurrentState = FlowPanelState.None;
            SceneManager.LoadScene("SampleScene");
        }

        public void ReturnToMainMenu()
        {
            Time.timeScale = 1f;
            CurrentState = FlowPanelState.None;
            SceneManager.LoadScene("Main_Menu");
        }

        void HideAllPanels()
        {
            if (pausePanel != null) pausePanel.SetActive(false);
            if (gameOverPanel != null) gameOverPanel.SetActive(false);
            if (victoryPanel != null) victoryPanel.SetActive(false);
        }
    }
}