using UnityEngine;

namespace CuriesCrucible.UI
{
    /// <summary>
    /// Memberikan efek ambient hidup (2.5D Mouse Parallax, Breathing Zoom, & Floating Title)
    /// pada Main Menu tanpa mengubah layout dasar Inspector dan 100% bebas Coroutine.
    /// </summary>
    public class MainMenuAmbientEffect : MonoBehaviour
    {
        [Header("Referensi Layer UI (Tarik dari Hierarchy)")]
        [SerializeField] private RectTransform latarRect;
        [SerializeField] private RectTransform towerRect;
        [SerializeField] private RectTransform balkonRect;
        [SerializeField] private RectTransform judulRect;

        [Header("1. Efek 2.5D Mouse Parallax (dalam pixel)")]
        [Tooltip("Jarak geser maksimal Latar (paling kecil karena paling jauh).")]
        [SerializeField] private float latarParallax = 12f;
        [Tooltip("Jarak geser maksimal Tower (sedang).")]
        [SerializeField] private float towerParallax = 24f;
        [Tooltip("Jarak geser maksimal Balkon (paling besar karena paling dekat).")]
        [SerializeField] private float balkonParallax = 36f;
        [Tooltip("Kehalusan gerakan mengikuti mouse.")]
        [SerializeField] private float parallaxSmoothness = 4f;

        [Header("2. Efek Breathing Zoom pada Latar")]
        [Tooltip("Scale dasar sedikit > 1 agar pinggir layar tidak bolong saat parallax geser.")]
        [SerializeField] private float latarBaseScale = 1.04f;
        [SerializeField] private float breathAmplitude = 0.015f;
        [SerializeField] private float breathSpeed = 0.6f;

        [Header("3. Efek Melayang Halus pada Judul")]
        [SerializeField] private float titleFloatAmplitude = 8f;
        [SerializeField] private float titleFloatSpeed = 1.4f;

        private Vector2 _latarStartPos;
        private Vector2 _towerStartPos;
        private Vector2 _balkonStartPos;
        private Vector2 _judulStartPos;
        private Vector3 _latarStartScale = Vector3.one;

        private Vector2 _currentMouseOffset;
        private float _timer;

        private void Start()
        {
            if (latarRect != null)
            {
                _latarStartPos = latarRect.anchoredPosition;
                _latarStartScale = latarRect.localScale;
            }
            if (towerRect != null) _towerStartPos = towerRect.anchoredPosition;
            if (balkonRect != null) _balkonStartPos = balkonRect.anchoredPosition;
            if (judulRect != null) _judulStartPos = judulRect.anchoredPosition;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _timer += dt;

            // 1. Hitung posisi mouse ternormalisasi [-1 .. 1] secara dinamis (aman WebGL resize/fullscreen)
            float screenW = Mathf.Max(1f, Screen.width);
            float screenH = Mathf.Max(1f, Screen.height);
            float normX = Mathf.Clamp((Input.mousePosition.x / screenW - 0.5f) * 2f, -1f, 1f);
            float normY = Mathf.Clamp((Input.mousePosition.y / screenH - 0.5f) * 2f, -1f, 1f);

            // Arah berlawanan dari mouse agar terasa seperti kamera yang menoleh
            Vector2 targetMouseOffset = new Vector2(-normX, -normY);
            _currentMouseOffset = Vector2.Lerp(_currentMouseOffset, targetMouseOffset, dt * parallaxSmoothness);

            // Terapkan Parallax ke masing-masing layer
            if (latarRect != null)
            {
                latarRect.anchoredPosition = _latarStartPos + (_currentMouseOffset * latarParallax);

                // 2. Terapkan Breathing Zoom pada Latar
                float breath = latarBaseScale + Mathf.Sin(_timer * breathSpeed) * breathAmplitude;
                latarRect.localScale = _latarStartScale * breath;
            }

            if (towerRect != null)
            {
                towerRect.anchoredPosition = _towerStartPos + (_currentMouseOffset * towerParallax);
            }

            if (balkonRect != null)
            {
                balkonRect.anchoredPosition = _balkonStartPos + (_currentMouseOffset * balkonParallax);
            }

            // 3. Terapkan Floating halus pada Judul
            if (judulRect != null)
            {
                float floatY = Mathf.Sin(_timer * titleFloatSpeed) * titleFloatAmplitude;
                judulRect.anchoredPosition = _judulStartPos + new Vector2(0f, floatY);
            }
        }
    }
}