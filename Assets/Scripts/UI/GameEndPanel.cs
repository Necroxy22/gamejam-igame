using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CuriesCrucible.UI
{
    /// <summary>
    /// Panel Akhir Permainan (Victory & Game Over):
    /// Muncul saat pemain memenangkan permainan (seluruh wave tuntas)
    /// atau saat HP Menara habis (Game Over).
    /// </summary>
    public class GameEndPanel : MonoBehaviour
    {
        [Header("Root")]
        public GameObject panelRoot;

        [Header("Teks")]
        public Text headerTitleText;
        public Text subtitleText;
        public Text resultDetailText;

        [Header("Tombol")]
        public Button restartButton;

        [Header("Teks Panel (bisa diedit di Inspector; kosong = pakai teks Scene Editor)")]
        [SerializeField] private string victoryTitle = "KEMENANGAN ALKIMIA!";
        [SerializeField] private string victorySubtitle = "Menara Marie Curie Berhasil Dipertahankan!";
        [TextArea(2, 4)]
        [SerializeField] private string victoryDetail =
            "Eksperimen Unstable Amalgam berhasil dinetralisir sempurna!\n" +
            "Formula kesetimbangan kimia Marie Curie telah menyelamatkan kota dari malapetaka.";

        [SerializeField] private string gameOverTitle = "MENARA RUNTUH!";
        [SerializeField] private string gameOverSubtitle = "Reaksi Kimia Telah Menembus Pertahanan...";
        [TextArea(2, 4)]
        [SerializeField] private string gameOverDetail =
            "Mutan berhasil mencapai kuali laboratorium utama!\n" +
            "Evaluasi kembali taktik pH dan racik ramuan penahan sebelum gelombang mendekat.";

        void Awake()
        {
            if (restartButton != null)
                restartButton.onClick.AddListener(RestartGame);
        }

        public void ShowVictory()
        {
            if (SteampunkGameFlowUI.Instance != null)
            {
                SteampunkGameFlowUI.Instance.ShowVictory();
                return;
            }

            if (panelRoot != null)
                panelRoot.SetActive(true);
            else
                gameObject.SetActive(true);

            if (headerTitleText != null && !string.IsNullOrEmpty(victoryTitle))
            {
                headerTitleText.text = victoryTitle;
            }

            if (subtitleText != null && !string.IsNullOrEmpty(victorySubtitle))
            {
                subtitleText.text = victorySubtitle;
            }

            if (resultDetailText != null && !string.IsNullOrEmpty(victoryDetail))
            {
                resultDetailText.text = victoryDetail;
            }

            Time.timeScale = 0f;
        }

        public void ShowGameOver()
        {
            if (SteampunkGameFlowUI.Instance != null)
            {
                SteampunkGameFlowUI.Instance.ShowGameOver();
                return;
            }

            if (panelRoot != null)
                panelRoot.SetActive(true);
            else
                gameObject.SetActive(true);

            if (headerTitleText != null && !string.IsNullOrEmpty(gameOverTitle))
            {
                headerTitleText.text = gameOverTitle;
            }

            if (subtitleText != null && !string.IsNullOrEmpty(gameOverSubtitle))
            {
                subtitleText.text = gameOverSubtitle;
            }

            if (resultDetailText != null && !string.IsNullOrEmpty(gameOverDetail))
            {
                resultDetailText.text = gameOverDetail;
            }

            Time.timeScale = 0f;
        }

        public void RestartGame()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
