using System;
using CuriesCrucible.Arena25D;
using CuriesCrucible.Audio;
using CuriesCrucible.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace CuriesCrucible.UI
{
    /// <summary>
    /// Mengelola panel kemenangan Canvas/GameEnd pada SampleScene:
    /// - Menonaktifkan GameEnd di awal permainan.
    /// - Menampilkan catatan total waktu bermain (MM:SS) dan persentase sisa darah menara (%)
    ///   setelah sekuens Ending / Victory Cutscene selesai.
    /// - Memblokir lemparan ramuan, menghentikan timeScale, memutar BGM Ending,
    ///   serta menghubungkan tombol ULANG dan KELUAR.
    /// Tanpa Coroutine, kompatibel Unity 2022.3.62f3.
    /// </summary>
    [DisallowMultipleComponent]
    public class EndingVictoryPopupController : MonoBehaviour
    {
        public static EndingVictoryPopupController Instance { get; private set; }

        [Header("Panel Kemenangan (Canvas/GameEnd — otomatis dicari jika kosong)")]
        [FormerlySerializedAs("endingVictoryPanel")]
        [SerializeField] private GameObject gameEndPanel;

        [FormerlySerializedAs("timerText")]
        [SerializeField] private TMP_Text winTimerText;
        [FormerlySerializedAs("legacyTimerText")]
        [SerializeField] private Text legacyWinTimerText;

        [SerializeField] private TMP_Text winTowerHealthPercentText;
        [SerializeField] private Text legacyWinTowerHealthPercentText;

        [FormerlySerializedAs("retryButton")]
        [SerializeField] private Button winRestartButton;
        [FormerlySerializedAs("exitButton")]
        [SerializeField] private Button winExitButton;

        [Header("Scene Tujuan")]
        [SerializeField] private string gameplaySceneName = "SampleScene";
        [SerializeField] private string mainMenuSceneName = "Main_Menu";

        private bool _victoryShown;
        private bool _pendingDelayedVictory;
        private float _delayedVictoryTimer;
        private float _delayedVictoryDuration;

        private void Awake()
        {
            if (Instance == null)
                Instance = this;

            ResolvePopupReferences();
            WireButtons();

            if (gameEndPanel != null)
                gameEndPanel.SetActive(false);
        }

        private void Start()
        {
            ResolvePopupReferences();
            WireButtons();

            if (gameEndPanel != null && !_victoryShown)
                gameEndPanel.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (winRestartButton != null)
                winRestartButton.onClick.RemoveListener(OnRestartClicked);

            if (winExitButton != null)
                winExitButton.onClick.RemoveListener(OnExitClicked);
        }

        private void Update()
        {
            if (!_pendingDelayedVictory || _victoryShown)
                return;

            _delayedVictoryTimer += Time.unscaledDeltaTime;
            if (_delayedVictoryTimer >= _delayedVictoryDuration)
            {
                _pendingDelayedVictory = false;
                ShowVictory();
            }
        }

        public void BeginVictoryWithDelay(float delaySeconds = 1.0f)
        {
            if (_victoryShown || _pendingDelayedVictory)
                return;

            GameOverPopupController.Instance?.FreezeHudTimer();
            GameOverPopupController.Instance?.SetHudForcedHidden(true);
            GameplayUIBridge bridge = GameplayUIBridge.Instance ?? FindObjectOfType<GameplayUIBridge>();
            if (bridge != null)
                bridge.HideGameplayHUD();

            GameAudioManager.Instance?.LockAndFadeOutGameplayBGM(Mathf.Max(0.1f, delaySeconds));
            _delayedVictoryDuration = Mathf.Max(0f, delaySeconds);
            _delayedVictoryTimer = 0f;
            _pendingDelayedVictory = true;

            if (_delayedVictoryDuration <= 0f)
            {
                _pendingDelayedVictory = false;
                ShowVictory();
            }
        }

        public void ShowVictory()
        {
            float elapsed = GameOverPopupController.Instance != null
                ? GameOverPopupController.Instance.ElapsedTime
                : 0f;
            ShowVictory(elapsed);
        }

        public void ShowVictory(float elapsedSeconds)
        {
            if (_victoryShown)
                return;

            _victoryShown = true;

            GameEndPanel endPanel = GameEndPanel.Instance ?? FindObjectOfType<GameEndPanel>(true);
            if (endPanel != null)
            {
                endPanel.ShowVictory(elapsedSeconds);
                return;
            }

            ResolvePopupReferences();
            WireButtons();

            if (GameOverPopupController.Instance != null)
            {
                GameOverPopupController.Instance.FreezeHudTimer();
                GameOverPopupController.Instance.SetHudForcedHidden(true);
            }

            GameplayUIBridge bridge = GameplayUIBridge.Instance ?? FindObjectOfType<GameplayUIBridge>();
            if (bridge != null)
                bridge.HideGameplayHUD();

            string formattedTime = FormatElapsedTime(elapsedSeconds);
            if (winTimerText != null)
                winTimerText.text = formattedTime;
            if (legacyWinTimerText != null)
                legacyWinTimerText.text = formattedTime;

            string formattedHealthPercent = FormatTowerHealthPercent();
            if (winTowerHealthPercentText != null)
                winTowerHealthPercentText.text = formattedHealthPercent;
            if (legacyWinTowerHealthPercentText != null)
                legacyWinTowerHealthPercentText.text = formattedHealthPercent;

            ArenaThrowTargeting targeting = FindObjectOfType<ArenaThrowTargeting>();
            if (targeting != null)
                targeting.SetInputBlocked(true);

            Time.timeScale = 0f;

            if (gameEndPanel != null)
                gameEndPanel.SetActive(true);
            else
                Debug.LogWarning("[EndingVictoryPopupController] Panel Canvas/GameEnd tidak ditemukan di Canvas.");

            GameAudioManager.Instance?.PlayGameEndAudio();
        }

        public void OnRestartClicked()
        {
            Time.timeScale = 1f;
            if (gameEndPanel != null)
                gameEndPanel.SetActive(false);

            GameOverPopupController.Instance?.SetHudForcedHidden(false);
            GameplayUIBridge.Instance?.RestoreGameplayHUD();
            PrologueTutorialManager.Instance?.ResetAfterVictoryCutscene();
            ZombieIntroSpotlight.ResetIntroduced();
            GameAudioManager.Instance?.StopBgmForSceneTransition();
            SceneManager.LoadScene(gameplaySceneName);
        }

        public void OnRetryClicked()
        {
            OnRestartClicked();
        }

        public void OnExitClicked()
        {
            Time.timeScale = 1f;
            if (gameEndPanel != null)
                gameEndPanel.SetActive(false);

            GameAudioManager.Instance?.StopBgmForSceneTransition();
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private static string FormatElapsedTime(float seconds)
        {
            int totalSeconds = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int mins = totalSeconds / 60;
            int secs = totalSeconds % 60;
            return string.Format("{0:00}:{1:00}", mins, secs);
        }

        private static string FormatTowerHealthPercent()
        {
            TowerHealthManager tower = TowerHealthManager.Instance ?? FindObjectOfType<TowerHealthManager>();
            int currentHealth = tower != null ? tower.Health : 0;
            int maxHealth = (tower != null && tower.maxHealth > 0) ? tower.maxHealth : 1;
            int healthPercent = Mathf.Clamp(Mathf.RoundToInt(((float)currentHealth / maxHealth) * 100f), 0, 100);
            return string.Format("{0}%", healthPercent);
        }

        private void WireButtons()
        {
            if (winRestartButton != null)
            {
                winRestartButton.onClick.RemoveListener(OnRestartClicked);
                winRestartButton.onClick.AddListener(OnRestartClicked);
            }

            if (winExitButton != null)
            {
                winExitButton.onClick.RemoveListener(OnExitClicked);
                winExitButton.onClick.AddListener(OnExitClicked);
            }
        }

        private void ResolvePopupReferences()
        {
            if (gameEndPanel == null)
                gameEndPanel = FindGameEndPanelInCanvas();

            if (gameEndPanel == null)
                return;

            Transform root = gameEndPanel.transform;

            if (winTimerText == null && legacyWinTimerText == null)
                FindWinTimerText(root);

            if (winTowerHealthPercentText == null && legacyWinTowerHealthPercentText == null)
                FindWinTowerHealthText(root);

            if (winRestartButton == null || winExitButton == null)
                FindPopupButtons(root);
        }

        private GameObject FindGameEndPanelInCanvas()
        {
            Canvas mainCanvas = GetComponentInParent<Canvas>();
            if (mainCanvas == null && GameplayUIBridge.Instance != null)
                mainCanvas = GameplayUIBridge.Instance.canvas;

            if (mainCanvas != null)
            {
                GameObject foundOnMain = FindGameEndUnderTransform(mainCanvas.transform);
                if (foundOnMain != null)
                    return foundOnMain;
            }

            GameObject namedCanvas = GameObject.Find("Canvas");
            if (namedCanvas != null)
            {
                GameObject foundOnNamed = FindGameEndUnderTransform(namedCanvas.transform);
                if (foundOnNamed != null)
                    return foundOnNamed;
            }

            Canvas[] allCanvases = FindObjectsOfType<Canvas>(true);
            for (int i = 0; i < allCanvases.Length; i++)
            {
                if (allCanvases[i] == null)
                    continue;
                GameObject found = FindGameEndUnderTransform(allCanvases[i].transform);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static GameObject FindGameEndUnderTransform(Transform rootTf)
        {
            if (rootTf == null)
                return null;

            Transform exactGameEnd = rootTf.Find("GameEnd");
            if (exactGameEnd != null)
                return exactGameEnd.gameObject;

            Transform[] descendants = rootTf.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < descendants.Length; i++)
            {
                Transform t = descendants[i];
                if (t != null && t.gameObject.name.Equals("GameEnd", StringComparison.OrdinalIgnoreCase))
                    return t.gameObject;
            }

            for (int i = 0; i < rootTf.childCount; i++)
            {
                Transform child = rootTf.GetChild(i);
                if (child == null)
                    continue;

                if (ContainsNameKeyword(child.name, "gameend", "endingvictorypanel", "endingvictory", "ending_victory", "victorypanel", "victory_panel"))
                    return child.gameObject;
            }

            return null;
        }

        private void FindWinTimerText(Transform root)
        {
            TMP_Text[] tmpTexts = root.GetComponentsInChildren<TMP_Text>(true);

            winTimerText = FindExactTmp(tmpTexts, "Txt_WinTimer")
                           ?? FindExactTmp(tmpTexts, "Text (TMP) (1)");

            if (winTimerText != null)
                return;

            for (int i = 0; i < tmpTexts.Length; i++)
            {
                TMP_Text t = tmpTexts[i];
                if (t == null || t == winTowerHealthPercentText || t.GetComponentInParent<Button>() != null)
                    continue;

                string goName = t.gameObject.name;
                if (ContainsNameKeyword(goName, "title", "judul"))
                    continue;

                string txt = t.text != null ? t.text.Trim() : string.Empty;
                if (txt == "10:10" || txt == "00:00" || ContainsNameKeyword(goName, "timer", "waktu", "time"))
                {
                    winTimerText = t;
                    return;
                }
            }

            Text[] legacyTexts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < legacyTexts.Length; i++)
            {
                Text t = legacyTexts[i];
                if (t == null || t == legacyWinTowerHealthPercentText || t.GetComponentInParent<Button>() != null)
                    continue;

                string goName = t.gameObject.name;
                if (ContainsNameKeyword(goName, "title", "judul"))
                    continue;

                string txt = t.text != null ? t.text.Trim() : string.Empty;
                if (txt == "10:10" || txt == "00:00" || ContainsNameKeyword(goName, "timer", "waktu", "time"))
                {
                    legacyWinTimerText = t;
                    return;
                }
            }
        }

        private void FindWinTowerHealthText(Transform root)
        {
            TMP_Text[] tmpTexts = root.GetComponentsInChildren<TMP_Text>(true);

            TMP_Text exact = FindExactTmp(tmpTexts, "Txt_WinTowerHealth")
                             ?? FindExactTmp(tmpTexts, "Text (TMP) (2)");
            if (exact != null && exact != winTimerText)
            {
                winTowerHealthPercentText = exact;
                return;
            }

            for (int i = 0; i < tmpTexts.Length; i++)
            {
                TMP_Text t = tmpTexts[i];
                if (t == null || t == winTimerText || t.GetComponentInParent<Button>() != null)
                    continue;

                string goName = t.gameObject.name;
                if (ContainsNameKeyword(goName, "title", "judul"))
                    continue;

                string txt = t.text != null ? t.text.Trim() : string.Empty;
                if (txt.EndsWith("%", StringComparison.Ordinal) ||
                    ContainsNameKeyword(goName, "health", "darah", "tower", "percent", "persen", "hp"))
                {
                    winTowerHealthPercentText = t;
                    return;
                }
            }

            Text[] legacyTexts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < legacyTexts.Length; i++)
            {
                Text t = legacyTexts[i];
                if (t == null || t == legacyWinTimerText || t.GetComponentInParent<Button>() != null)
                    continue;

                string goName = t.gameObject.name;
                if (ContainsNameKeyword(goName, "title", "judul"))
                    continue;

                string txt = t.text != null ? t.text.Trim() : string.Empty;
                if (txt.EndsWith("%", StringComparison.Ordinal) ||
                    ContainsNameKeyword(goName, "health", "darah", "tower", "percent", "persen", "hp"))
                {
                    legacyWinTowerHealthPercentText = t;
                    return;
                }
            }
        }

        private static TMP_Text FindExactTmp(TMP_Text[] texts, string exactName)
        {
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text t = texts[i];
                if (t != null && t.GetComponentInParent<Button>() == null &&
                    t.gameObject.name.Equals(exactName, StringComparison.OrdinalIgnoreCase))
                {
                    return t;
                }
            }
            return null;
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

                if (winRestartButton == null &&
                    (ContainsNameKeyword(label, "ulang", "retry", "restart", "coba") ||
                     ContainsNameKeyword(goName, "ulang", "retry", "restart")))
                {
                    winRestartButton = btn;
                }
                else if (winExitButton == null &&
                    (ContainsNameKeyword(label, "keluar", "exit", "quit", "menu") ||
                     ContainsNameKeyword(goName, "keluar", "exit", "quit", "menu")))
                {
                    winExitButton = btn;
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
