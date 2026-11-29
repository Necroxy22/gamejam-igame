using UnityEngine;

namespace CuriesCrucible.UI
{
    /// <summary>
    /// Menggerakkan beberapa UI Image asap secara pelan (drift, rotasi halus, dan naik-turun)
    /// dengan sistem looping di luar batas layar. 100% bebas Coroutine & aman WebGL Fullscreen.
    /// </summary>
    public class MainMenuSmokeDrift : MonoBehaviour
    {
        [Header("Daftar Objek Asap (Tarik dari Hierarchy)")]
        [SerializeField] private RectTransform[] smokePuffs;

        [Header("Pengaturan Gerakan Asap")]
        [Tooltip("Kecepatan geser ke kanan (pakai angka negatif jika ingin gerak ke kiri).")]
        [SerializeField] private float baseDriftSpeed = 28f;
        [Tooltip("Kecepatan putar halus per detik (derajat).")]
        [SerializeField] private float baseRotateSpeed = 3.5f;
        [Tooltip("Tinggi ayunan naik-turun halus (pixel).")]
        [SerializeField] private float bobAmplitude = 18f;
        [SerializeField] private float bobSpeed = 0.6f;

        [Header("Batas Looping Layar (Aman hingga 21:9)")]
        [Tooltip("Jarak X dari tengah sebelum asap dipindah balik ke sisi seberang.")]
        [SerializeField] private float wrapHalfWidth = 1550f;

        private Vector2[] _startPositions;
        private float[] _speedMultipliers;
        private float[] _rotateDirections;
        private float _timer;

        private void Start()
        {
            if (smokePuffs == null || smokePuffs.Length == 0) return;

            int count = smokePuffs.Length;
            _startPositions = new Vector2[count];
            _speedMultipliers = new float[count];
            _rotateDirections = new float[count];

            for (int i = 0; i < count; i++)
            {
                if (smokePuffs[i] != null)
                    _startPositions[i] = smokePuffs[i].anchoredPosition;

                // Variasi kecepatan & arah putar otomatis tiap gumpalan agar tidak seragam
                _speedMultipliers[i] = 0.75f + (i % 3) * 0.25f;
                _rotateDirections[i] = (i % 2 == 0) ? 1f : -1f;
            }
        }

        private void Update()
        {
            if (smokePuffs == null || _startPositions == null) return;

            float dt = Time.unscaledDeltaTime;
            _timer += dt;

            for (int i = 0; i < smokePuffs.Length; i++)
            {
                RectTransform puff = smokePuffs[i];
                if (puff == null) continue;

                Vector2 pos = puff.anchoredPosition;

                // 1. Geser horizontal pelan
                pos.x += baseDriftSpeed * _speedMultipliers[i] * dt;

                // Looping mulus di luar batas layar (aman untuk 16:9 hingga 21:9)
                if (baseDriftSpeed > 0f && pos.x > wrapHalfWidth)
                    pos.x = -wrapHalfWidth;
                else if (baseDriftSpeed < 0f && pos.x < -wrapHalfWidth)
                    pos.x = wrapHalfWidth;

                // 2. Ayunan vertikal tipis
                pos.y = _startPositions[i].y + Mathf.Sin(_timer * bobSpeed + i * 1.7f) * bobAmplitude;
                puff.anchoredPosition = pos;

                // 3. Rotasi sangat pelan agar asap terasa bergulung
                puff.Rotate(0f, 0f, baseRotateSpeed * _rotateDirections[i] * dt);
            }
        }
    }
}