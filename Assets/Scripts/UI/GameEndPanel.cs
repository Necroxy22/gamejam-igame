using System;
using System.Collections.Generic;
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
    /// Panel Kemenangan (Canvas/GameEnd) pada SampleScene:
    /// - Menonaktifkan GameEnd di awal permainan.
    /// - Menampilkan judul WIN, total waktu bermain (MM:SS), dan persentase sisa darah menara (%)
    ///   setelah sekuens Ending / Victory Cutscene selesai.
    /// - Menghubungkan tombol ULANG (restart SampleScene) dan KELUAR (kembali ke Main_Menu).
    /// - Kekalahan (Game Over) tetap ditangani terpisah oleh GameOverPopupController (GameoverPanel).
    /// Tanpa Coroutine, kompatibel Unity 2022.3.62f3.
    /// </summary>
    [DisallowMultipleComponent]
    public class GameEndPanel : MonoBehaviour
    {
        public static GameEndPanel Instance { get; private set; }

        [Header("Root")]
        [SerializeField] private GameObject panelRoot;

        [Header("Teks Victory (TMP_Text)")]
        [SerializeField] private TMP_Text winTitleText;
        [SerializeField] private TMP_Text winMessageText;
        [SerializeField] private TMP_Text winTimerText;
        [SerializeField] private TMP_Text winTowerHealthPercentText;

        [Header("Variasi Kata-Kata Kemenangan (Acak)")]
        [TextArea(2, 4)]
        [SerializeField] private string[] winMessages = new string[]
        {
            "Menara berhasil dipertahankan! Eksperimen alkimia Marie Curie menyelamatkan laboratorium!",
            "Reaksi kesetimbangan sempurna! Seluruh gelombang mutan berhasil dinetralisir.",
            "Tidak ada satu pun zombie yang sanggup menembus benteng kuali alkimia!",
            "Sains dan ketepatan racikan terbukti lebih kuat daripada gerombolan mutan.",
            "Laboratorium aman terkendali—saatnya mencatat formula kemenangan ini ke jurnal!",
            "Kemenangan gemilang! Setiap tetes ramuan mendarat tepat sasaran.",
            "Unstable Amalgam tak berkutik menghadapi racikan paling stabil di Paris!",
            "Pertahanan kokoh hingga akhir! Kota terselamatkan berkat ketelitianmu.",
            "Semua ancaman berhasil dilumpuhkan—eksperimen pertahanan dinyatakan sukses besar!",
            "Kuali tetap menyala dan menara berdiri tegak. Kemenangan mutlak untuk alkimia!"
        };

        [Header("Animasi Ketik Pesan Kemenangan")]
        [SerializeField] private float messageStartDelay = 1.0f;
        [SerializeField] private float charactersPerSecond = 35f;

        [Header("Tombol")]
        [SerializeField] private Button restartButton;
        [SerializeField] private Button exitButton;

        [Header("Pengaturan Judul & Scene")]
        [Tooltip("Kosongkan untuk mempertahankan teks judul dari Scene Editor (mis. 'WIN').")]
        [SerializeField] private string winTitleOverride = "";
        [SerializeField] private string gameplaySceneName = "SampleScene";
        [SerializeField] private string mainMenuSceneName = "Main_Menu";

        private bool _victoryShown;
        private bool _pendingDelayedVictory;
        private float _delayedVictoryTimer;
        private float _delayedVictoryDuration;
        private bool _isTypingMessage;
        private float _messageDelayTimer;
        private float _typeCharAccumulator;
        private int _visibleCharCount;
        private string _fullWinMessage = string.Empty;

        private void Awake()
        {
            if (Instance == null)
                Instance = this;

            ResolveReferences();
            WireButtons();

            GameObject rootObj = GetPanelRootObject();
            if (rootObj != null)
                rootObj.SetActive(false);
        }

        private void Start()
        {
            ResolveReferences();
            WireButtons();

            GameObject rootObj = GetPanelRootObject();
            if (rootObj != null && !_victoryShown)
                rootObj.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (restartButton != null)
                restartButton.onClick.RemoveListener(RestartGame);

            if (exitButton != null)
                exitButton.onClick.RemoveListener(ExitToMainMenu);
        }

        private void Update()
        {
            if (_pendingDelayedVictory && !_victoryShown)
            {
                _delayedVictoryTimer += Time.unscaledDeltaTime;
                if (_delayedVictoryTimer >= _delayedVictoryDuration)
                {
                    _pendingDelayedVictory = false;
                    ShowVictory();
                }
                return;
            }

            if (!_isTypingMessage || !_victoryShown || winMessageText == null)
                return;

            float dt = Time.unscaledDeltaTime;

            if (_messageDelayTimer < Mathf.Max(0f, messageStartDelay))
            {
                _messageDelayTimer += dt;
                if (_messageDelayTimer < Mathf.Max(0f, messageStartDelay))
                    return;
            }

            if (string.IsNullOrEmpty(_fullWinMessage))
            {
                _isTypingMessage = false;
                return;
            }

            float cps = Mathf.Max(1f, charactersPerSecond);
            _typeCharAccumulator += dt * cps;

            int targetCount = Mathf.Min(_fullWinMessage.Length, Mathf.FloorToInt(_typeCharAccumulator));
            if (targetCount > _visibleCharCount)
            {
                _visibleCharCount = targetCount;
                winMessageText.text = _fullWinMessage.Substring(0, _visibleCharCount);
            }

            if (_visibleCharCount >= _fullWinMessage.Length)
            {
                winMessageText.text = _fullWinMessage;
                _isTypingMessage = false;
            }
        }

        public void ConfigureReferences(
            GameObject root,
            TMP_Text titleText,
            TMP_Text timerText,
            TMP_Text towerHealthPercentText,
            Button restart,
            Button exit = null)
        {
            panelRoot = root;
            winTitleText = titleText;
            winTimerText = timerText;
            winTowerHealthPercentText = towerHealthPercentText;
            restartButton = restart;
            exitButton = exit;
            WireButtons();
        }

        /// <summary>
        /// Fallback jeda hening berbasis Time.unscaledDeltaTime sebelum Canvas/GameEnd muncul
        /// apabila cutscene PrologueTutorialManager tidak aktif di scene.
        /// </summary>
        public void BeginVictoryWithDelay(float delaySeconds = 1.0f)
        {
            if (_victoryShown || _pendingDelayedVictory)
                return;

            GameOverPopupController.Instance?.FreezeHudTimer();
            GameOverPopupController.Instance?.SetHudForcedHidden(true);

            GameplayUIBridge bridge = GameplayUIBridge.Instance ?? FindObjectOfType<GameplayUIBridge>();
            if (bridge != null)
                bridge.HideGameplayHUD();

            ArenaThrowTargeting targeting = FindObjectOfType<ArenaThrowTargeting>();
            if (targeting != null)
                targeting.SetInputBlocked(true);

            GameAudioManager.Instance?.LockAndFadeOutGameplayBGM(Mathf.Max(0.1f, delaySeconds));

            if (!gameObject.activeInHierarchy && delaySeconds > 0f)
            {
                EndingVictoryPopupController hostCtrl =
                    EndingVictoryPopupController.Instance ?? FindObjectOfType<EndingVictoryPopupController>();
                if (hostCtrl == null)
                {
                    Canvas c = FindObjectOfType<Canvas>();
                    if (c != null)
                        hostCtrl = c.gameObject.AddComponent<EndingVictoryPopupController>();
                }
                if (hostCtrl != null && hostCtrl.gameObject.activeInHierarchy)
                {
                    hostCtrl.BeginVictoryWithDelay(delaySeconds);
                    return;
                }
            }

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

            ResolveReferences();
            WireButtons();

            if (GameOverPopupController.Instance != null)
            {
                GameOverPopupController.Instance.FreezeHudTimer();
                GameOverPopupController.Instance.SetHudForcedHidden(true);
            }

            GameplayUIBridge bridge = GameplayUIBridge.Instance ?? FindObjectOfType<GameplayUIBridge>();
            if (bridge != null)
                bridge.HideGameplayHUD();

            if (winTitleText != null)
            {
                if (!string.IsNullOrEmpty(winTitleOverride))
                    winTitleText.text = winTitleOverride;
                else if (string.IsNullOrWhiteSpace(winTitleText.text))
                    winTitleText.text = "WIN";
            }

            if (winMessageText != null)
            {
                string pickedMessage = PickRandomWinMessage();
                _fullWinMessage = !string.IsNullOrEmpty(pickedMessage) ? pickedMessage : string.Empty;
                winMessageText.text = string.Empty;
                _messageDelayTimer = 0f;
                _typeCharAccumulator = 0f;
                _visibleCharCount = 0;
                _isTypingMessage = !string.IsNullOrEmpty(_fullWinMessage);
            }

            if (winTimerText != null)
                winTimerText.text = FormatElapsedTime(elapsedSeconds);

            if (winTowerHealthPercentText != null)
                winTowerHealthPercentText.text = FormatTowerHealthPercent();

            ArenaThrowTargeting targeting = FindObjectOfType<ArenaThrowTargeting>();
            if (targeting != null)
                targeting.SetInputBlocked(true);

            Time.timeScale = 0f;

            GameObject rootObj = GetPanelRootObject();
            if (rootObj != null)
                rootObj.SetActive(true);

            GameAudioManager.Instance?.PlayGameEndAudio();
        }

        /// <summary>
        /// Kekalahan tetap ditangani terpisah oleh GameOverPopupController (GameoverPanel).
        /// </summary>
        public void ShowGameOver()
        {
            GameObject rootObj = GetPanelRootObject();
            if (rootObj != null)
                rootObj.SetActive(false);

            GameOverPopupController gameOver = GameOverPopupController.Instance ?? FindObjectOfType<GameOverPopupController>();
            if (gameOver != null)
                gameOver.ShowGameOver();
        }

        public void RestartGame()
        {
            Time.timeScale = 1f;
            _victoryShown = false;
            ResetTypewriterState();

            GameObject rootObj = GetPanelRootObject();
            if (rootObj != null)
                rootObj.SetActive(false);

            GameOverPopupController.Instance?.SetHudForcedHidden(false);
            GameplayUIBridge.Instance?.RestoreGameplayHUD();
            PrologueTutorialManager.Instance?.ResetAfterVictoryCutscene();
            ZombieIntroSpotlight.ResetIntroduced();
            GameAudioManager.Instance?.StopBgmForSceneTransition();
            SceneManager.LoadScene(gameplaySceneName);
        }

        public void ExitToMainMenu()
        {
            Time.timeScale = 1f;
            _victoryShown = false;
            ResetTypewriterState();

            GameObject rootObj = GetPanelRootObject();
            if (rootObj != null)
                rootObj.SetActive(false);

            GameAudioManager.Instance?.StopBgmForSceneTransition();
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private void ResetTypewriterState()
        {
            _pendingDelayedVictory = false;
            _delayedVictoryTimer = 0f;
            _delayedVictoryDuration = 0f;
            _isTypingMessage = false;
            _messageDelayTimer = 0f;
            _typeCharAccumulator = 0f;
            _visibleCharCount = 0;
            _fullWinMessage = string.Empty;
        }

        private GameObject GetPanelRootObject()
        {
            return panelRoot != null ? panelRoot : gameObject;
        }

        private string PickRandomWinMessage()
        {
            if (winMessages == null || winMessages.Length == 0)
                return null;

            List<string> validMessages = new List<string>(winMessages.Length);
            for (int i = 0; i < winMessages.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(winMessages[i]))
                    validMessages.Add(winMessages[i]);
            }

            if (validMessages.Count == 0)
                return null;

            int index = UnityEngine.Random.Range(0, validMessages.Count);
            return validMessages[index];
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
            if (restartButton != null)
            {
                restartButton.onClick.RemoveListener(RestartGame);
                restartButton.onClick.AddListener(RestartGame);
            }

            if (exitButton != null)
            {
                exitButton.onClick.RemoveListener(ExitToMainMenu);
                exitButton.onClick.AddListener(ExitToMainMenu);
            }
        }

        public void ResolveReferences()
        {
            if (panelRoot == null)
                panelRoot = FindGameEndPanelObject();

            Transform root = GetPanelRootObject().transform;

            if (winTitleText == null)
                FindWinTitleText(root);

            if (winTimerText == null)
                FindWinTimerText(root);

            if (winTowerHealthPercentText == null)
                FindWinTowerHealthText(root);

            if (winMessageText == null)
                FindWinMessageText(root);

            if (restartButton == null || exitButton == null)
                FindPopupButtons(root);
        }

        private GameObject FindGameEndPanelObject()
        {
            if (gameObject.name.Equals("GameEnd", StringComparison.OrdinalIgnoreCase))
                return gameObject;

            Canvas parentCanvas = GetComponentInParent<Canvas>();
            if (parentCanvas != null)
            {
                Transform exact = FindGameEndUnder(parentCanvas.transform);
                if (exact != null)
                    return exact.gameObject;
            }

            GameObject namedCanvas = GameObject.Find("Canvas");
            if (namedCanvas != null)
            {
                Transform exact = FindGameEndUnder(namedCanvas.transform);
                if (exact != null)
                    return exact.gameObject;
            }

            Canvas[] allCanvases = FindObjectsOfType<Canvas>(true);
            for (int i = 0; i < allCanvases.Length; i++)
            {
                if (allCanvases[i] == null)
                    continue;
                Transform exact = FindGameEndUnder(allCanvases[i].transform);
                if (exact != null)
                    return exact.gameObject;
            }

            return gameObject;
        }

        private static Transform FindGameEndUnder(Transform rootTf)
        {
            if (rootTf == null)
                return null;

            Transform direct = rootTf.Find("GameEnd");
            if (direct != null)
                return direct;

            Transform[] descendants = rootTf.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < descendants.Length; i++)
            {
                if (descendants[i] != null &&
                    descendants[i].gameObject.name.Equals("GameEnd", StringComparison.OrdinalIgnoreCase))
                {
                    return descendants[i];
                }
            }

            return null;
        }

        private void FindWinTitleText(Transform root)
        {
            TMP_Text[] tmpTexts = root.GetComponentsInChildren<TMP_Text>(true);

            winTitleText = FindExactTmp(tmpTexts, "Txt_WinTitle")
                           ?? FindExactTmp(tmpTexts, "Text (TMP)");

            if (winTitleText != null)
                return;

            for (int i = 0; i < tmpTexts.Length; i++)
            {
                TMP_Text t = tmpTexts[i];
                if (t == null || t == winTimerText || t == winTowerHealthPercentText || t.GetComponentInParent<Button>() != null)
                    continue;

                string txt = t.text != null ? t.text.Trim() : string.Empty;
                if (ContainsNameKeyword(txt, "win", "victory", "menang") ||
                    ContainsNameKeyword(t.gameObject.name, "title", "judul"))
                {
                    winTitleText = t;
                    return;
                }
            }
        }

        private void FindWinTimerText(Transform root)
        {
            TMP_Text[] tmpTexts = root.GetComponentsInChildren<TMP_Text>(true);

            TMP_Text exact = FindExactTmp(tmpTexts, "Txt_WinTimer")
                             ?? FindExactTmp(tmpTexts, "Text (TMP) (1)");
            if (exact != null && exact != winTitleText)
            {
                winTimerText = exact;
                return;
            }

            for (int i = 0; i < tmpTexts.Length; i++)
            {
                TMP_Text t = tmpTexts[i];
                if (t == null || t == winTitleText || t == winTowerHealthPercentText || t.GetComponentInParent<Button>() != null)
                    continue;

                string txt = t.text != null ? t.text.Trim() : string.Empty;
                if (txt == "10:10" || txt == "00:00" ||
                    ContainsNameKeyword(t.gameObject.name, "timer", "waktu", "time"))
                {
                    winTimerText = t;
                    return;
                }
            }
        }

        private void FindWinTowerHealthText(Transform root)
        {
            TMP_Text[] tmpTexts = root.GetComponentsInChildren<TMP_Text>(true);

            TMP_Text exact = FindExactTmp(tmpTexts, "Txt_WinTowerHealth")
                             ?? FindExactTmp(tmpTexts, "Text (TMP) (2)");
            if (exact != null && exact != winTitleText && exact != winTimerText)
            {
                winTowerHealthPercentText = exact;
                return;
            }

            for (int i = 0; i < tmpTexts.Length; i++)
            {
                TMP_Text t = tmpTexts[i];
                if (t == null || t == winTitleText || t == winTimerText || t.GetComponentInParent<Button>() != null)
                    continue;

                string txt = t.text != null ? t.text.Trim() : string.Empty;
                if (txt.EndsWith("%", StringComparison.Ordinal) ||
                    ContainsNameKeyword(t.gameObject.name, "health", "darah", "tower", "percent", "persen", "hp"))
                {
                    winTowerHealthPercentText = t;
                    return;
                }
            }
        }

        private void FindWinMessageText(Transform root)
        {
            TMP_Text[] tmpTexts = root.GetComponentsInChildren<TMP_Text>(true);

            TMP_Text exact = FindExactTmp(tmpTexts, "Txt_WinMessage")
                             ?? FindExactTmp(tmpTexts, "Txt_WinSubtitle")
                             ?? FindExactTmp(tmpTexts, "Text (TMP) (3)");
            if (exact != null && exact != winTitleText && exact != winTimerText && exact != winTowerHealthPercentText)
            {
                winMessageText = exact;
                return;
            }

            for (int i = 0; i < tmpTexts.Length; i++)
            {
                TMP_Text t = tmpTexts[i];
                if (t == null || t == winTitleText || t == winTimerText || t == winTowerHealthPercentText ||
                    t.GetComponentInParent<Button>() != null)
                    continue;

                if (ContainsNameKeyword(t.gameObject.name, "message", "pesan", "subtitle", "desc", "quote", "ucapan"))
                {
                    winMessageText = t;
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

                if (restartButton == null &&
                    (ContainsNameKeyword(label, "ulang", "retry", "restart", "coba") ||
                     ContainsNameKeyword(goName, "ulang", "retry", "restart")))
                {
                    restartButton = btn;
                }
                else if (exitButton == null &&
                    (ContainsNameKeyword(label, "keluar", "exit", "quit", "menu") ||
                     ContainsNameKeyword(goName, "keluar", "exit", "quit", "menu")))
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
