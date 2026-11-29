using System;
using CuriesCrucible.Arena25D;
using CuriesCrucible.Audio;
using CuriesCrucible.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CuriesCrucible.UI
{
    /// <summary>
    /// Mengelola popup Game Over pada SampleScene:
    /// - Menonaktifkan popup di awal permainan.
    /// - Mencatat waktu bertahan hidup (elapsedTime) selama gameplay aktif.
    /// - Menampilkan timer MM:SS, menghentikan timeScale, memblokir lemparan ramuan,
    ///   dan menghubungkan tombol RETRY serta KELUAR saat HP menara <= 0.
    /// Tanpa Coroutine, kompatibel Unity 2022.3.62f3.
    /// </summary>
    [DisallowMultipleComponent]
    public class GameOverPopupController : MonoBehaviour
    {
        [Header("Popup Game Over (opsional, otomatis dicari di Canvas jika kosong)")]
        [SerializeField] private GameObject gameOverPanel;
        [SerializeField] private TMP_Text timerText;
        [SerializeField] private Text legacyTimerText;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button exitButton;

        [Header("HUD Timer & Wave (opsional, otomatis dicari di Canvas jika kosong)")]
        [SerializeField] private TMP_Text hudTimerText;
        [SerializeField] private TMP_Text hudWaveText;

        [Header("Scene Tujuan")]
        [SerializeField] private string gameplaySceneName = "SampleScene";
        [SerializeField] private string mainMenuSceneName = "Main_Menu";

        private float _elapsedTime;
        private bool _gameOverShown;
        private TowerHealthManager _subscribedTower;
        private string _lastHudTimer = string.Empty;
        private string _lastHudWave = string.Empty;

        private void Awake()
        {
            ResolvePopupReferences();
            ResolveHudReferences();
            WireButtons();

            if (gameOverPanel != null)
                gameOverPanel.SetActive(false);

            RefreshHudVisibilityAndTexts(force: true);
        }

        private void Start()
        {
            SubscribeTower();
            ResolveHudReferences();

            if (gameOverPanel != null && !_gameOverShown)
                gameOverPanel.SetActive(false);

            RefreshHudVisibilityAndTexts(force: true);
        }

        private void OnDestroy()
        {
            if (_subscribedTower != null)
                _subscribedTower.OnGameOver -= HandleTowerGameOver;

            if (retryButton != null)
                retryButton.onClick.RemoveListener(OnRetryClicked);

            if (exitButton != null)
                exitButton.onClick.RemoveListener(OnExitClicked);
        }

        private void Update()
        {
            if (_gameOverShown)
                return;

            SubscribeTower();

            TowerHealthManager tower = TowerHealthManager.Instance;
            if (tower != null && (tower.IsGameOver || tower.Health <= 0))
            {
                ShowGameOver();
                return;
            }

            bool isTutorialActive = IsTutorialRunning();
            bool isVictory = WaveManager.Instance != null && WaveManager.Instance.IsGameComplete;

            if (!isTutorialActive && !isVictory && Time.timeScale > 0f)
            {
                _elapsedTime += Time.deltaTime;
            }

            RefreshHudVisibilityAndTexts(force: false);
        }

        private static bool IsTutorialRunning()
        {
            PrologueTutorialManager ptm = PrologueTutorialManager.Instance;
            if (ptm != null && ptm.CurrentState != PrologueState.NotStarted && ptm.CurrentState != PrologueState.Completed)
                return true;

            if (WaveManager.Instance != null && WaveManager.Instance.isPausedByTutorial)
                return true;

            return false;
        }

        private void RefreshHudVisibilityAndTexts(bool force)
        {
            ResolveHudReferences();

            bool showHud = !IsTutorialRunning();
            if (hudTimerText != null && hudTimerText.gameObject.activeSelf != showHud)
                hudTimerText.gameObject.SetActive(showHud);
            if (hudWaveText != null && hudWaveText.gameObject.activeSelf != showHud)
                hudWaveText.gameObject.SetActive(showHud);

            if (!showHud)
                return;

            string formattedTime = FormatElapsedTime(_elapsedTime);
            if (hudTimerText != null && (force || _lastHudTimer != formattedTime))
            {
                _lastHudTimer = formattedTime;
                hudTimerText.text = formattedTime;
            }

            int totalWaves = (WaveManager.Instance != null && WaveManager.Instance.TotalWaves > 0)
                ? WaveManager.Instance.TotalWaves
                : 5;
            int currentWave = (WaveManager.Instance != null)
                ? Mathf.Clamp(WaveManager.Instance.CurrentWaveIndex + 1, 1, totalWaves)
                : 1;
            string formattedWave = string.Format("{0}/{1}", currentWave, totalWaves);

            if (hudWaveText != null && (force || _lastHudWave != formattedWave))
            {
                _lastHudWave = formattedWave;
                hudWaveText.text = formattedWave;
            }
        }

        private void SubscribeTower()
        {
            TowerHealthManager tower = TowerHealthManager.Instance;
            if (tower == null || _subscribedTower == tower)
                return;

            if (_subscribedTower != null)
                _subscribedTower.OnGameOver -= HandleTowerGameOver;

            _subscribedTower = tower;
            _subscribedTower.OnGameOver += HandleTowerGameOver;
        }

        private void HandleTowerGameOver()
        {
            ShowGameOver();
        }

        public void ShowGameOver()
        {
            if (_gameOverShown)
                return;

            _gameOverShown = true;

            ResolvePopupReferences();
            WireButtons();

            string formattedTime = FormatElapsedTime(_elapsedTime);
            if (timerText != null)
                timerText.text = formattedTime;
            if (legacyTimerText != null)
                legacyTimerText.text = formattedTime;

            ArenaThrowTargeting targeting = FindObjectOfType<ArenaThrowTargeting>();
            if (targeting != null)
                targeting.SetInputBlocked(true);

            Time.timeScale = 0f;

            if (gameOverPanel != null)
                gameOverPanel.SetActive(true);

            GameAudioManager.Instance?.PlayContinueBGM();
        }

        public void OnRetryClicked()
        {
            Time.timeScale = 1f;
            ZombieIntroSpotlight.ResetIntroduced();
            SceneManager.LoadScene(gameplaySceneName);
        }

        public void OnExitClicked()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private static string FormatElapsedTime(float seconds)
        {
            int totalSeconds = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int mins = totalSeconds / 60;
            int secs = totalSeconds % 60;
            return string.Format("{0:00}:{1:00}", mins, secs);
        }

        private void WireButtons()
        {
            if (retryButton != null)
            {
                retryButton.onClick.RemoveListener(OnRetryClicked);
                retryButton.onClick.AddListener(OnRetryClicked);
            }

            if (exitButton != null)
            {
                exitButton.onClick.RemoveListener(OnExitClicked);
                exitButton.onClick.AddListener(OnExitClicked);
            }
        }

        private void ResolvePopupReferences()
        {
            if (gameOverPanel == null)
                gameOverPanel = FindGameOverPanelInCanvas();

            if (gameOverPanel == null)
                return;

            Transform root = gameOverPanel.transform;

            if (timerText == null && legacyTimerText == null)
                FindTimerText(root);

            if (retryButton == null || exitButton == null)
                FindPopupButtons(root);
        }

        private void ResolveHudReferences()
        {
            if (hudTimerText != null && hudWaveText != null)
                return;

            Canvas mainCanvas = GetComponentInParent<Canvas>();
            if (mainCanvas == null && GameplayUIBridge.Instance != null)
                mainCanvas = GameplayUIBridge.Instance.canvas;
            if (mainCanvas == null)
                mainCanvas = FindObjectOfType<Canvas>();
            if (mainCanvas == null)
                return;

            Transform canvasTf = mainCanvas.transform;
            if (hudTimerText == null)
                hudTimerText = FindTmpChildByName(canvasTf, "Txt_HudTimer");
            if (hudWaveText == null)
                hudWaveText = FindTmpChildByName(canvasTf, "Txt_HudWave");
        }

        private static TMP_Text FindTmpChildByName(Transform root, string exactName)
        {
            Transform direct = root.Find(exactName);
            if (direct != null)
            {
                TMP_Text directTmp = direct.GetComponent<TMP_Text>();
                if (directTmp != null)
                    return directTmp;
            }

            TMP_Text[] all = root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].gameObject.name.Equals(exactName, StringComparison.OrdinalIgnoreCase))
                    return all[i];
            }

            return null;
        }

        private GameObject FindGameOverPanelInCanvas()
        {
            Canvas mainCanvas = GetComponentInParent<Canvas>();
            if (mainCanvas == null && GameplayUIBridge.Instance != null)
                mainCanvas = GameplayUIBridge.Instance.canvas;
            if (mainCanvas == null)
                mainCanvas = FindObjectOfType<Canvas>();
            if (mainCanvas == null)
                return null;

            Transform canvasTf = mainCanvas.transform;
            for (int i = 0; i < canvasTf.childCount; i++)
            {
                Transform child = canvasTf.GetChild(i);
                if (child == null)
                    continue;

                if (ContainsText(child, "GAME OVER") || ContainsNameKeyword(child.name, "gameover", "game over", "game_over"))
                    return child.gameObject;
            }

            return null;
        }

        private void FindTimerText(Transform root)
        {
            TMP_Text[] tmpTexts = root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < tmpTexts.Length; i++)
            {
                TMP_Text t = tmpTexts[i];
                if (t == null) continue;
                string txt = t.text != null ? t.text.Trim() : string.Empty;
                if (txt == "10:10" || ContainsNameKeyword(t.gameObject.name, "timer", "waktu", "time"))
                {
                    timerText = t;
                    return;
                }
            }

            Text[] legacyTexts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < legacyTexts.Length; i++)
            {
                Text t = legacyTexts[i];
                if (t == null) continue;
                string txt = t.text != null ? t.text.Trim() : string.Empty;
                if (txt == "10:10" || ContainsNameKeyword(t.gameObject.name, "timer", "waktu", "time"))
                {
                    legacyTimerText = t;
                    return;
                }
            }
        }

        private void FindPopupButtons(Transform root)
        {
            Button[] buttons = root.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button btn = buttons[i];
                if (btn == null) continue;

                string label = GetButtonLabel(btn);
                string goName = btn.gameObject.name;

                if (retryButton == null &&
                    (ContainsNameKeyword(label, "retry", "ulang", "coba") || ContainsNameKeyword(goName, "retry", "ulang")))
                {
                    retryButton = btn;
                }
                else if (exitButton == null &&
                    (ContainsNameKeyword(label, "keluar", "exit", "quit") || ContainsNameKeyword(goName, "keluar", "exit", "quit")))
                {
                    exitButton = btn;
                }
            }
        }

        private static string GetButtonLabel(Button btn)
        {
            TMP_Text tmp = btn.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null && !string.IsNullOrEmpty(tmp.text))
                return tmp.text;

            Text legacy = btn.GetComponentInChildren<Text>(true);
            if (legacy != null && !string.IsNullOrEmpty(legacy.text))
                return legacy.text;

            return string.Empty;
        }

        private static bool ContainsText(Transform root, string target)
        {
            TMP_Text[] tmpTexts = root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < tmpTexts.Length; i++)
            {
                if (tmpTexts[i] != null && !string.IsNullOrEmpty(tmpTexts[i].text) &&
                    tmpTexts[i].text.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            Text[] legacyTexts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < legacyTexts.Length; i++)
            {
                if (legacyTexts[i] != null && !string.IsNullOrEmpty(legacyTexts[i].text) &&
                    legacyTexts[i].text.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        private static bool ContainsNameKeyword(string source, params string[] keywords)
        {
            if (string.IsNullOrEmpty(source))
                return false;

            for (int i = 0; i < keywords.Length; i++)
            {
                if (source.IndexOf(keywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }
    }
}
