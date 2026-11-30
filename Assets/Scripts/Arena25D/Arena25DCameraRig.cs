using UnityEngine;

namespace CuriesCrucible.Arena25D
{
    /// <summary>
    /// Menjaga framing arena 16:9 tetap utuh di segala rasio layar (penting untuk build WebGL
    /// yang bisa dibuka di jendela browser dengan ukuran apa pun).
    ///
    /// Mode:
    ///  - FixedSize : orthographic size selalu sama (framing 16:9 bisa terpotong di layar lebar/tinggi).
    ///  - FitWidth  : lebar arena selalu terlihat penuh (default, rekomendasi untuk arena statis 16:9).
    ///  - FitHeight : tinggi arena selalu terlihat penuh.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public class Arena25DCameraRig : MonoBehaviour
    {
        public enum FitMode
        {
            FixedSize,
            FitWidth,
            FitHeight
        }

        [Header("Framing")]
        public FitMode fitMode = FitMode.FitWidth;

        [Tooltip("Dipakai saat fitMode = FixedSize.")]
        public float fixedSize = 4.8f;

        [Tooltip("Lebar arena yang harus selalu masuk ke layar (world unit).")]
        public float designWidth = 17.2f;

        [Tooltip("Tinggi arena yang harus selalu masuk ke layar (world unit).")]
        public float designHeight = 9.6f;

        [Tooltip("Kosongkan untuk memakai Screen.width / Screen.height.")]
        public Camera targetCamera;

        [Tooltip("Jangan sentuh kamera kalau ukurannya sudah pas.")]
        public float aspectTolerance = 0.002f;

        [Header("Position Lock")]
        [Tooltip("Kunci posisi kamera di (lockX, lockY, lockZ) agar framing arena 16:9 selalu presisi.")]
        public bool lockPosition = true;
        public Vector3 arenaCenterPosition = new Vector3(0f, 0f, -10f);

        [Header("Batas Background Arena (Anti-Bar Biru WebGL Fullscreen)")]
        [Tooltip("SpriteRenderer BG_Arena sebagai batas mutlak viewport kamera. Kosongkan untuk deteksi otomatis.")]
        [SerializeField] public SpriteRenderer arenaBackgroundRenderer;
        [Tooltip("Jika aktif, orthographicSize dan posisi X/Y kamera selalu di-clamp rapat ke dalam bounds BG_Arena.")]
        public bool clampToArenaBounds = true;

        public const float FixedCameraZ = -10f;

        [Header("Zoom Scroll (opsional)")]
        [Tooltip("Aktifkan zoom kamera lewat scroll wheel / pinch.")]
        public bool allowScrollZoom = true;
        [Tooltip("Perubahan ukuran per satu notch scroll.")]
        public float scrollZoomStep = 0.35f;
        [Tooltip("Batas offset zoom minimum (negatif = zoom in).")]
        public float minZoomOffset = -1.6f;
        [Tooltip("Batas offset zoom maksimum (positif = zoom out).")]
        public float maxZoomOffset = 1.6f;
        [Tooltip("Durasi transisi halus scroll zoom kamera (detik).")]
        [Range(0.05f, 1.0f)]
        public float scrollZoomSmoothDuration = 0.25f;

        Camera _camera;
        float _zoomOffset;
        float _targetZoomOffset;
        float _zoomStartOffset;
        float _zoomTransitionElapsed;
        bool _isZoomAnimating;
        bool _isQuitting;
        int _lastScreenWidth = -1;
        int _lastScreenHeight = -1;

        void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        void OnEnable()
        {
            if (_isQuitting || !gameObject.activeInHierarchy || !enabled)
                return;

            CacheCamera();
            ResolveArenaBackground();
            ForceRefreshFraming();
        }

        /// <summary>
        /// Sinkronisasi instan framing kamera & batas BG_Arena saat ukuran layar / mode fullscreen WebGL berubah.
        /// </summary>
        public void ForceRefreshFraming()
        {
            if (Screen.width <= 0 || Screen.height <= 0)
                return;

            _lastScreenWidth = Screen.width;
            _lastScreenHeight = Screen.height;
            Apply();
            ApplyBoundsAndZLock();
        }

        void Update()
        {
            if (Application.isPlaying)
            {
                if (Screen.width > 0 && Screen.height > 0 &&
                    (Screen.width != _lastScreenWidth || Screen.height != _lastScreenHeight))
                {
                    ForceRefreshFraming();
                }

                HandleScrollZoom();
                return;
            }

            _zoomOffset = _targetZoomOffset;
            _isZoomAnimating = false;
            Apply();
        }

        void LateUpdate()
        {
            if (Application.isPlaying && _isZoomAnimating)
            {
                _zoomTransitionElapsed += Time.unscaledDeltaTime;
                float duration = Mathf.Max(0.05f, scrollZoomSmoothDuration);
                float normalizedTime = Mathf.Clamp01(_zoomTransitionElapsed / duration);
                float eased = Mathf.SmoothStep(0f, 1f, normalizedTime);
                _zoomOffset = Mathf.Lerp(_zoomStartOffset, _targetZoomOffset, eased);

                if (normalizedTime >= 1f)
                {
                    _zoomOffset = _targetZoomOffset;
                    _isZoomAnimating = false;
                }
            }

            Apply();
            ApplyBoundsAndZLock();
        }

        void HandleScrollZoom()
        {
            if (!allowScrollZoom || !Application.isPlaying)
                return;

            // Jangan zoom saat game dijeda / craft terbuka (timeScale 0).
            if (Time.timeScale <= 0f)
                return;

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) < 0.01f)
                return;

            _zoomStartOffset = _zoomOffset;
            _targetZoomOffset = Mathf.Clamp(_targetZoomOffset - scroll * scrollZoomStep, minZoomOffset, maxZoomOffset);
            _zoomTransitionElapsed = 0f;
            _isZoomAnimating = true;
            CuriesCrucible.Audio.GameAudioManager.Instance?.PlayCameraZoomSFX();
        }

        void CacheCamera()
        {
            if (targetCamera != null)
            {
                _camera = targetCamera;
                return;
            }

            _camera = GetComponent<Camera>();
            if (_camera == null)
                _camera = Camera.main;
        }

        SpriteRenderer ResolveArenaBackground()
        {
            if (_isQuitting || !gameObject.activeInHierarchy)
                return null;

            if (arenaBackgroundRenderer != null)
                return arenaBackgroundRenderer.gameObject.activeInHierarchy ? arenaBackgroundRenderer : null;

            GameObject bgGo = GameObject.Find("BG_Arena");
            if (bgGo != null && bgGo.activeInHierarchy)
            {
                arenaBackgroundRenderer = bgGo.GetComponent<SpriteRenderer>();
                if (arenaBackgroundRenderer != null)
                    return arenaBackgroundRenderer;
            }

            GameObject arenaGo = GameObject.Find("Arena_25D");
            if (arenaGo != null && arenaGo.activeInHierarchy)
            {
                Transform env = arenaGo.transform.Find("Environment_Layers");
                Transform bgT = env != null ? env.Find("BG_Arena") : null;
                if (bgT != null && bgT.gameObject.activeInHierarchy)
                {
                    arenaBackgroundRenderer = bgT.GetComponent<SpriteRenderer>();
                    if (arenaBackgroundRenderer != null)
                        return arenaBackgroundRenderer;
                }
            }

            return null;
        }

        void Apply()
        {
            if (Screen.width <= 0 || Screen.height <= 0)
                return;

            if (_camera == null)
            {
                CacheCamera();
                if (_camera == null)
                    return;
            }

            if (!_camera.orthographic)
                return;

            float aspect = GetAspect();
            float size = ResolveSize(aspect) + _zoomOffset;
            size = ClampSizeToArenaBounds(size, aspect);

            if (Mathf.Abs(_camera.orthographicSize - size) > aspectTolerance)
                _camera.orthographicSize = size;

            if (lockPosition)
            {
                Vector3 desired = arenaCenterPosition;
                desired.z = FixedCameraZ;
                _camera.transform.position = ClampPositionToArenaBounds(desired, _camera.orthographicSize, aspect);
            }
        }

        void ApplyBoundsAndZLock()
        {
            if (Screen.width <= 0 || Screen.height <= 0)
                return;

            if (_camera == null)
            {
                CacheCamera();
                if (_camera == null)
                    return;
            }

            if (!_camera.orthographic)
                return;

            float aspect = GetAspect();
            float clampedSize = ClampSizeToArenaBounds(_camera.orthographicSize, aspect);
            if (Mathf.Abs(_camera.orthographicSize - clampedSize) > 0.0005f)
                _camera.orthographicSize = clampedSize;

            Vector3 pos = lockPosition ? arenaCenterPosition : _camera.transform.position;
            pos.z = FixedCameraZ;
            pos = ClampPositionToArenaBounds(pos, _camera.orthographicSize, aspect);
            pos.z = FixedCameraZ;
            _camera.transform.position = pos;
        }

        float ClampSizeToArenaBounds(float requestedSize, float aspect)
        {
            float minSize = 1.5f;
            float size = Mathf.Max(minSize, requestedSize);

            if (!clampToArenaBounds)
                return size;

            SpriteRenderer bg = ResolveArenaBackground();
            if (bg == null || !bg.gameObject.activeInHierarchy)
                return size;

            Bounds b = bg.bounds;
            if (b.size.x <= 1f || b.size.y <= 1f)
                return size;

            float maxAllowed = Mathf.Min(b.extents.y, b.extents.x / Mathf.Max(0.01f, aspect));
            return Mathf.Clamp(size, minSize, Mathf.Max(minSize, maxAllowed));
        }

        Vector3 ClampPositionToArenaBounds(Vector3 desiredPos, float orthoSize, float aspect)
        {
            desiredPos.z = FixedCameraZ;

            if (!clampToArenaBounds)
                return desiredPos;

            SpriteRenderer bg = ResolveArenaBackground();
            if (bg == null || !bg.gameObject.activeInHierarchy)
                return desiredPos;

            Bounds b = bg.bounds;
            if (b.size.x <= 1f || b.size.y <= 1f)
                return desiredPos;

            float halfHeight = orthoSize;
            float halfWidth = halfHeight * Mathf.Max(0.01f, aspect);

            float minX = b.min.x + halfWidth;
            float maxX = b.max.x - halfWidth;
            float clampedX = (minX <= maxX) ? Mathf.Clamp(desiredPos.x, minX, maxX) : b.center.x;

            float minY = b.min.y + halfHeight;
            float maxY = b.max.y - halfHeight;
            float clampedY = (minY <= maxY) ? Mathf.Clamp(desiredPos.y, minY, maxY) : b.center.y;

            return new Vector3(clampedX, clampedY, FixedCameraZ);
        }

        float ResolveSize(float aspect)
        {
            switch (fitMode)
            {
                case FitMode.FitWidth:
                    return (designWidth * 0.5f) / Mathf.Max(0.01f, aspect);

                case FitMode.FitHeight:
                    return designHeight * 0.5f;

                default:
                    return fixedSize;
            }
        }

        float GetAspect()
        {
            if (_camera != null && _camera.targetTexture != null && _camera.targetTexture.height > 0)
                return Mathf.Max(0.01f, _camera.targetTexture.width / (float)_camera.targetTexture.height);

            if (_camera != null && _camera.pixelWidth > 0 && _camera.pixelHeight > 0)
                return Mathf.Max(0.01f, _camera.pixelWidth / (float)_camera.pixelHeight);

            return Mathf.Max(0.01f, Screen.width / (float)Mathf.Max(1, Screen.height));
        }

        /// <summary>Orthographic size yang akan dipakai kamera saat ini (berguna untuk tooltip/debug).</summary>
        public float CurrentSize
        {
            get
            {
                if (_camera == null)
                    CacheCamera();
                return _camera != null ? _camera.orthographicSize : 0f;
            }
        }
    }
}